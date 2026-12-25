// A made-up game that runs for hours in minutes, to find what grows
// (Test/Soak/README.md). Each class below is one kind of work that a game does in
// every frame, and can run alone. What it keeps alive is the same at every
// 1000th frame, so memory that grows between two samples is lost.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using XLua;

[assembly: CSharpCallLua(typeof(Action<int>), typeof(Action<Soak.Enemy, bool>), typeof(Func<int, int>), typeof(Func<int, int, double>),
    typeof(Func<Soak.Enemy, int, bool>))]

namespace Soak
{
    [CSharpCallLua] public delegate void EnemyAction(Enemy enemy);
    [CSharpCallLua] public delegate double WorkFunction(int frame, Dictionary<string, int> data, List<int> list, byte[] bytes, LuaTable table);
    [CSharpCallLua] public interface IBrain { int Think(int frame); string Mood { get; set; } }

    [GCOptimize, LuaCallCSharp]
    public struct Place
    {
        public float X, Y;
        public Place(float x, float y) { X = x; Y = y; }
    }

    [LuaCallCSharp]
    public class Enemy
    {
        public int Id, Health = 100;
        public string Name;
        public Place Place;
        public List<int> Items = new List<int>();
        public event Action<int> Died;
        // Never emptied by the game: a handler that stays here is a leak of whoever added it.
        public static event Action<int> AnyDied;
        public static int AnyDiedHandlers { get { return AnyDied == null ? 0 : AnyDied.GetInvocationList().Length; } }

        public Enemy(int id) { Id = id; Name = "enemy " + id; Items.Add(id); }

        public int Hit(int damage)
        {
            Health -= damage;
            if (Health <= 0 && Died != null) Died(Id);
            if (Health <= 0 && AnyDied != null) AnyDied(Id);
            return Health;
        }

        public int Hit(string weapon) { return Hit(weapon.Length); }
        public Place Move(Place by) { return Place = new Place(Place.X + by.X, Place.Y + by.Y); }
        public void Fail(string why) { throw new InvalidOperationException(why); }
        public void Later(Action<int> callback) { Events.Callbacks.Enqueue(callback); }
    }

    public abstract class Part
    {
        public abstract void Frame(int frame);
        public abstract long LuaBytes { get; }

        public static void MustThrow<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("no error");
        }

        public static void Same(object actual, object expected)
        {
            if (!Equals(actual, expected)) throw new InvalidOperationException("got " + actual + ", expected " + expected);
        }
    }

    public abstract class EnvPart : Part
    {
        protected readonly LuaEnv Env = new LuaEnv();

        protected EnvPart(string code) { Env.DoString(code, "game"); }

        protected T Get<T>(string name) { return Env.Global.Get<T>(name); }

        public sealed override void Frame(int frame)
        {
            Run(frame);
            Env.Tick();
        }

        protected abstract void Run(int frame);

        public override long LuaBytes
        {
            get
            {
                Env.Tick();
                Env.FullGc();
                return Env.Memroy * 1024L;
            }
        }
    }

    // A script that makes C# objects, and delegates of new Lua functions, and drops them at once, with little other garbage. The samples come after full
    // collections and see nothing of it, so this part itself looks how many objects the env holds between them.
    public class Dropped : EnvPart
    {
        const int Most = 20000;
        readonly Action<int> make;

        public Dropped() : base(@"
            local Bullet = CS.Soak.Bullet
            local first = Bullet(0)
            function make(frame)
                for i = 1, 50 do local bullet = Bullet(i) end
                for i = 1, 5 do
                    first.Hit = function() return i end
                    local hit = first.Hit
                    first.Hit = nil
                end
            end")
        {
            make = Get<Action<int>>("make");
        }

        protected override void Run(int frame)
        {
            make(frame);
            // A new place is taken only when no dropped one is free, so an object at this one means that so many were held at once.
            if (Env.translator.objects.Get(Most) != null) throw new InvalidOperationException("the env holds " + Most + " objects that the script dropped");
        }
    }

    [LuaCallCSharp]
    public class Bullet
    {
        public int Id;
        public Action Hit;
        public Bullet(int id) { Id = id; }
    }

    // Enemies come, are kept in tables by id and by name, act for 200 frames and go.
    public class Objects : EnvPart
    {
        readonly EnemyAction add, remove;
        readonly Func<int, int, double> update;
        readonly Queue<Enemy> alive = new Queue<Enemy>();

        public Objects() : base(@"
            local Place = CS.Soak.Place
            local enemies, byName, count = {}, {}, 0
            function add(e) enemies[e.Id] = e  byName[e.Name] = { enemy = e, seen = 0 }  count = count + 1 end
            function update(frame, first)
                local e = enemies[first + frame % count]
                byName[e.Name].seen = frame
                e:Hit(1)
                e.Place = Place(1, 2)
                e:Move(Place(frame % 7, 1))
                return e.Items.Count + e.Place.X
            end
            function remove(e) enemies[e.Id] = nil  byName[e.Name] = nil  count = count - 1 end")
        {
            add = Get<EnemyAction>("add");
            remove = Get<EnemyAction>("remove");
            update = Get<Func<int, int, double>>("update");
        }

        protected override void Run(int frame)
        {
            var enemy = new Enemy(frame);
            alive.Enqueue(enemy);
            add(enemy);
            if (alive.Count > 200) remove(alive.Dequeue());
            update(frame, alive.Peek().Id);
        }
    }

    // Coroutines that wait some frames and end, some that are dropped while they wait.
    public class Coroutines : EnvPart
    {
        readonly Action<int> start, step;

        public Coroutines() : base(@"
            local waiting = {}
            local function wait(n) for i = 1, n do coroutine.yield(i) end end
            function start(frame)
                local e = CS.Soak.Enemy(frame)
                waiting[frame] = coroutine.create(function() local x = { frame } wait(10) pcall(wait, 10) return x, e:Hit(1) end)
                local w = coroutine.wrap(function(a) while true do a = coroutine.yield(a + 1) end end)
                w(1) w(2)
            end
            function step(frame)
                for f, co in pairs(waiting) do
                    coroutine.resume(co)
                    if coroutine.status(co) == 'dead' or (f % 3 == 0 and frame - f > 5) then waiting[f] = nil end
                end
            end")
        {
            start = Get<Action<int>>("start");
            step = Get<Action<int>>("step");
        }

        protected override void Run(int frame) { start(frame); step(frame); }
    }

    // Handlers and delegates made of Lua functions: added, called, removed or dropped.
    public class Events : EnvPart
    {
        public static readonly Queue<Action<int>> Callbacks = new Queue<Action<int>>();
        readonly EnemyAction watch;
        readonly Action<Enemy, bool> forget;
        readonly Queue<Enemy> watched = new Queue<Enemy>();

        public Events() : base(@"
            local Enemy = CS.Soak.Enemy
            local handlers, died = {}, 0
            local function onAny(id) died = died + 1 end
            function watch(e)
                local h = function(id) died = died + 1 end
                handlers[e.Id] = h
                e:Died('+', h)
                Enemy.AnyDied('+', onAny)
                e:Hit(200)
                e:Later(function(n) died = died + n end)
            end
            function forget(e, all)
                if all then e:Died('-', handlers[e.Id]) end
                handlers[e.Id] = nil
                Enemy.AnyDied('-', onAny)
            end")
        {
            watch = Get<EnemyAction>("watch");
            forget = Get<Action<Enemy, bool>>("forget");
        }

        protected override void Run(int frame)
        {
            var enemy = new Enemy(frame);
            watch(enemy);
            watched.Enqueue(enemy);
            if (watched.Count <= 50) return;
            forget(watched.Dequeue(), frame % 2 == 0); // every second object goes with its handler still on it
            Callbacks.Dequeue()(1);
            if (frame % 1000 == 0) Same(Enemy.AnyDiedHandlers, 50);
        }
    }

    // Errors of scripts and of C#, caught on both sides.
    public class Errors : EnvPart
    {
        readonly Func<Enemy, int, bool> caught;
        readonly Action<int> thrown, deep;

        public Errors() : base(@"
            local log = {}
            function caught(e, n)
                local ok, m = pcall(error, 'plain ' .. n)
                local ok2, m2 = pcall(function() return e.Nothing.x end)
                local ok3, m3 = pcall(e.Hit, e, {})
                local ok4, t = xpcall(function() error({ code = n }) end, function(err) return err end)
                local ok5, m5 = true
                if n % 10 == 0 then ok5, m5 = pcall(e.Fail, e, 'thrown ' .. n) ok5 = not ok5 end
                log[n % 100] = { m, m2, m3, t.code, m5 }
                return ok5 and not (ok or ok2 or ok3 or ok4)
            end
            function thrown(n) error('text ' .. n) end
            function deep(n) if n == 0 then error({}) end  return 1 + deep(n - 1) end")
        {
            caught = Get<Func<Enemy, int, bool>>("caught");
            thrown = Get<Action<int>>("thrown");
            deep = Get<Action<int>>("deep");
        }

        protected override void Run(int frame)
        {
            Same(caught(new Enemy(frame), frame), true);
            if (frame % 10 == 0) MustThrow<LuaException>(() => thrown(frame));
            if (frame % 100 == 0) MustThrow<LuaException>(() => deep(50));
            if (frame % 100 == 0) MustThrow<LuaException>(() => Env.DoString("return " + frame + " +", "broken"));
        }
    }

    // Tables and functions held by C#, with and without Dispose, interfaces, collections, bytes and strings in both directions.
    public class Values : EnvPart
    {
        readonly WorkFunction work;
        readonly Dictionary<string, int> data = new Dictionary<string, int> { { "a", 1 } };

        public Values() : base(@"
            local cache, queue, first, last = {}, {}, 1, 0
            config = { player = { name = 'x', hp = 2 } }
            function work(frame, data, list, bytes, t)
                cache['key ' .. frame] = frame
                cache['key ' .. frame - 100] = nil
                last = last + 1  queue[last] = { frame, tostring(frame) }
                if last - first > 50 then queue[first] = nil  first = first + 1 end
                t.back = { frame }
                t.sum = 0
                for k, v in pairs(list) do t.sum = t.sum + v end
                return data:get_Item('a') + #bytes + t.value
            end
            function brain(n) return { Mood = 'm' .. n, Think = function(self, f) return f + n end } end")
        {
            work = Get<WorkFunction>("work");
        }

        protected override void Run(int frame)
        {
            using (LuaTable t = Env.NewTable())
            {
                t.Set("value", frame);
                Same(work(frame, data, new List<int> { frame }, new byte[] { 1, 2 }, t), frame + 3.0);
                Same(t.Get<int>("sum"), frame);
                using (var back = t.Get<LuaTable>("back")) Same(back.Get<int, int>(1), frame);
            }
            Same(Env.Global.GetInPath<int>("config.player.hp"), 2);
            Env.Global.SetInPath("config.player.name", "n" + frame);
            var config = Env.Global.Get<LuaTable>("config"); // dropped without Dispose
            config.ForEach<string, LuaTable>((k, v) => v.Dispose());
            using (var make = Env.Global.Get<LuaFunction>("brain"))
            {
                var brain = make.Func<int, IBrain>(frame % 5);
                Same(brain.Think(1), 1 + frame % 5);
                brain.Mood = "good";
            }
            Same(Env.Global.Get<List<int>>("nothing"), null);
        }
    }

    // The same env runs the same file again and again, and code that is new each time.
    public class Reload : EnvPart
    {
        Func<int, int> tick;

        public Reload() : base("") { }

        protected override void Run(int frame)
        {
            if (frame % 10 == 0)
            {
                Env.DoString("local v = 0 function tick(n) v = v + n return v end", "tick");
                tick = Get<Func<int, int>>("tick");
                Same(tick(2), 2);
            }
            if (frame % 100 == 0)
            {
                Same(Env.DoString("local x" + frame + " = " + frame + " return x" + frame, "console " + frame)[0], (long)frame);
                Env.DoString("package.loaded.mod = nil package.preload.mod = function() return { " + frame + " } end return require('mod')[1]");
            }
        }
    }

    // Whole environments that a level makes and closes, beside one that stays.
    public class Envs : Part
    {
        readonly Enemy player = new Enemy(1);
        readonly List<LuaEnv> closing = new List<LuaEnv>();

        public override void Frame(int frame)
        {
            if (frame % 500 != 0) return;
            var env = new LuaEnv();
            Use(env, frame);
            closing.Add(env);
            closing.RemoveAll(Closed);
            if (closing.Count > 10) throw new InvalidOperationException("10 environments do not close");
        }

        // IL2CPP's collector takes an old address on the stack for a reference, so a delegate that nobody has can keep its
        // env open for a while. The next level closes it.
        static bool Closed(LuaEnv env)
        {
            env.Tick();
            try { env.Dispose(); }
            catch (InvalidOperationException) { return false; }
            return true;
        }

        // A delegate in a local variable would keep the env from closing.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void Use(LuaEnv env, int frame)
        {
            env.Global.Set("player", player);
            env.DoString(@"
                local h = function() end
                player:Died('+', h)
                co = coroutine.create(function() for i = 1, 100 do coroutine.yield(i) end end)
                coroutine.resume(co)
                big = {} for i = 1, 100 do big[i] = CS.Soak.Enemy(i) end
                function close() player:Died('-', h) end
                function add(n) return n + 1 end");
            using (var add = env.Global.Get<LuaFunction>("add")) Same(add.Func<int, int>(frame), frame + 1);
            using (var close = env.Global.Get<LuaFunction>("close")) close.Call();
        }

        public override long LuaBytes { get { return 0; } }
    }

#if XLUA_LUASCRIPT
    // The sandbox without the bridge: host functions, handles, coroutines, limits, and scripts made and closed.
    public class Scripts : Part
    {
        readonly LuaScript lua = Open();
        readonly Queue<LuaCoroutine> waiting = new Queue<LuaCoroutine>();

        static LuaScript Open()
        {
            var lua = new LuaScript(new LuaOptions { InstructionLimit = 1000000, MemoryLimit = 64 << 20 });
            lua.Register<long, long>("twice", n => n * 2);
            lua.Register("first", (ref LuaCall c) => c.Return(c.GetTable(0)));
            lua.Register("fail", (ref LuaCall c) => { throw new InvalidOperationException("from C#"); });
            lua.Load(@"
                state = { name = 'x' }
                local cache = {}
                function work(n)
                    cache['k' .. n] = { n }  cache['k' .. n - 100] = nil
                    local ok, e = pcall(fail)
                    return ok and 0 or twice(n) + #first({ 1, 2 }, 3)
                end
                function wait(n) local t = { n } for i = 1, 5 do coroutine.yield(i) end return t end
                function spin() while true do end end", "game");
            return lua;
        }

        public override void Frame(int frame)
        {
            Same(lua.Call<long>("work", frame), frame * 2L + 2);
            using (LuaTableRef state = lua.Globals.GetTable("state"))
            {
                state.Set("name", "n" + frame);
                Same(state.GetString("name"), "n" + frame);
            }
            waiting.Enqueue(lua.Start("wait", frame));
            foreach (LuaCoroutine co in waiting) if (co.IsYielded && frame % 2 == 0) co.Resume();
            if (waiting.Count > 15) waiting.Dequeue().Dispose(); // some have ended, some still wait
            if (frame % 10 == 0)
            {
                lua.Load("local v = 1 function tick(n) return n + v end", "tick");
                lua.Register<long, long>("twice", n => n * 2);
            }
            if (frame % 1000 == 0) MustThrow<LuaInstructionLimitException>(() => lua.Call("spin"));
            if (frame % 200 == 0)
            {
                using (LuaScript level = Open())
                {
                    Same(level.Call<long>("work", 1), 4L);
                    level.Start("wait", 1);
                }
            }
        }

        public override long LuaBytes { get { lua.CollectGarbage(); return lua.MemoryUsed; } }
    }
#endif

    public static class Program
    {
        const int Period = 1000;
        public static byte[] Garbage;

        static readonly Dictionary<string, Func<Part>> all = new Dictionary<string, Func<Part>>
        {
            { "objects", () => new Objects() }, { "coroutines", () => new Coroutines() }, { "events", () => new Events() },
            { "errors", () => new Errors() }, { "values", () => new Values() }, { "reload", () => new Reload() },
            { "envs", () => new Envs() }, { "dropped", () => new Dropped() },
#if XLUA_LUASCRIPT
            { "scripts", () => new Scripts() },
#endif
        };

        // Soak [frames] [frames between samples] [part ...]
        public static int Main(string[] args)
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            int frames = args.Length > 0 ? int.Parse(args[0]) : 1000000;
            int every = args.Length > 1 ? int.Parse(args[1]) : 50000;
            string[] names = args.Skip(2).ToArray();
            if (frames < 4 * every || every % Period != 0 || names.Any(n => !all.ContainsKey(n)))
            {
                Console.WriteLine("Soak [frames] [frames between samples, a multiple of " + Period + ", at most a quarter] [" + string.Join("|", all.Keys.ToArray()) + "]");
                return 2;
            }
            Console.WriteLine((Type.GetType("Mono.Runtime") != null ? "Mono" : ".NET " + Environment.Version) + ", " + frames.ToString("N0") + " frames of "
                + (names.Length == 0 ? "every part" : string.Join(", ", names)));
            Console.WriteLine("| Frame | Managed bytes | Lua bytes | malloc bytes | Process MB | us per frame |\n|---:|---:|---:|---:|---:|---:|");

            List<Part> parts = (names.Length == 0 ? all.Keys.ToArray() : names).Select(n => all[n]()).ToList();
            List<double> managed = new List<double>(), lua = new List<double>(), native = new List<double>(), time = new List<double>();
            var watch = new Stopwatch();
            var random = new Random(1);
            for (int frame = 1; frame <= frames; frame++)
            {
                watch.Start();
                // The other garbage of a game: without it the same objects land on the same few addresses in every frame.
                Garbage = new byte[random.Next(1000)];
                foreach (Part part in parts) part.Frame(frame);
                watch.Stop();
                if (frame % every != 0) continue;

                double micros = watch.Elapsed.TotalMilliseconds * 1000 / every;
                // A collected C# object frees a Lua reference (Tick), and that can free C# objects again.
                Collect();
                parts.Sum(p => p.LuaBytes);
                Collect();
                long luaBytes = parts.Sum(p => p.LuaBytes);
                managed.Add(Collect());
                lua.Add(luaBytes);
                native.Add(Malloced());
                time.Add(micros);
                Console.WriteLine("| {0:N0} | {1:N0} | {2:N0} | {3:N0} | {4} | {5:F1} |", frame, managed.Last(), luaBytes, native.Last(), ProcessMegabytes(), micros);
                watch.Reset();
            }

            // The first quarter is for caches that fill and code that is compiled.
            int skip = managed.Count / 4, third = (time.Count - skip) / 3 + 1;
            double m = Slope(managed, skip) / every, l = Slope(lua, skip) / every, n2 = Slope(native, skip) / every;
            double start = Median(time.Skip(skip).Take(third)), end = Median(time.Skip(time.Count - third));
            // The time is for a reader: other work on the machine moves it too much to fail a run.
            // In a short run a byte per frame is less than the runtimes' own ups and downs, so growth has to add up to something too.
            int judged = frames - skip * every;
            bool flat = !Grows(m, judged, 128 << 10) && !Grows(l, judged, 128 << 10) && !Grows(n2, judged, 256 << 10);
            Console.WriteLine("{0}: bytes per frame managed {1:F2}, Lua {2:F2}, malloc {3:F2}; {4:F1} us per frame after the first quarter, {5:F1} at the end",
                flat ? "SOAK_FLAT" : "SOAK_GROWS", m, l, n2, start, end);
            return flat ? 0 : 1;
        }

        static bool Grows(double bytesPerFrame, int frames, int least) { return bytesPerFrame >= 1 && bytesPerFrame * frames >= least; }

        static long Collect()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            return GC.GetTotalMemory(true);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MallInfo { public UIntPtr arena, ordblks, smblks, hblks, hblkhd, usmblks, fsmblks, uordblks, fordblks, keepcost; }

        [DllImport("libc.so.6")]
        static extern MallInfo mallinfo2();

        // What the whole process holds from malloc, the Lua states and the runtime's own data; 0 where glibc does not say.
        static long Malloced()
        {
            try
            {
                MallInfo info = mallinfo2();
                return (long)(info.uordblks.ToUInt64() + info.hblkhd.ToUInt64());
            }
            catch (Exception)
            {
                return 0;
            }
        }

        static string ProcessMegabytes()
        {
            if (!File.Exists("/proc/self/status")) return "-";
            string line = File.ReadAllLines("/proc/self/status").First(l => l.StartsWith("VmRSS:", StringComparison.Ordinal));
            return (long.Parse(line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[1]) / 1024).ToString();
        }

        // The median of the slopes between all pairs of samples, so that one odd sample does not decide.
        static double Slope(List<double> y, int skip)
        {
            var slopes = new List<double>();
            for (int i = skip; i < y.Count; i++)
                for (int j = i + 1; j < y.Count; j++) slopes.Add((y[j] - y[i]) / (j - i));
            return Median(slopes);
        }

        static double Median(IEnumerable<double> values)
        {
            double[] sorted = values.OrderBy(v => v).ToArray();
            return sorted[sorted.Length / 2];
        }
    }
}
