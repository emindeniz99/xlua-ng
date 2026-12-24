using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using XLua;

// The garbage of a frame. FRAME_DIR is the folder of the scripts, FRAME_ARGS one of
//   bytes <normal|careful> [frames]          what each part leaves in a frame, in C# and in Lua
//   idioms                                    what one line leaves, idioms.lua and the calls of C#
//   speed [words]                             the nanoseconds of each such line, or of those that contain the words
//   times <normal|careful> <lua mode> <frames> <copies of the ballast> <MB of C# objects> [parts, all of them, or "all"]
//   collect <copies of the ballast> <MB of C# objects>    what one whole collection of each side takes
// FRAME_BALLAST is a Lua file, FRAME_JIT=off turns LuaJIT's compiler off. README.md says the rest.
[assembly: CSharpCallLua(typeof(Action), typeof(Action<int>), typeof(Action<string>), typeof(IEnumerator))]

// Collections and delegates that Lua uses: float is configured, int is not.
[assembly: LuaCallCSharp(typeof(List<float>), typeof(Dictionary<string, float>), typeof(Action<float>))]

[CSharpCallLua] public delegate void TickFunction(float dt);
[CSharpCallLua] public delegate double CountFunction();
[CSharpCallLua] public delegate void SelfFunction(LuaTable self, float dt);
[CSharpCallLua] public delegate void HitHandler(object sender, HitArgs args);
[CSharpCallLua] public delegate void HurtHandler(Thing who, int amount);
[CSharpCallLua] public delegate bool DamageFunction(Thing target, ref int amount, out float factor);
[CSharpCallLua] public delegate string NameFunction(int i);
[CSharpCallLua] public delegate Vec3 PositionFunction();
[CSharpCallLua] public delegate IEnumerator GeneratorFunction();

[CSharpCallLua]
public interface IAi
{
    float Hp { get; set; }
    string Name { get; }
    float Think(float dt, Vec3 position);
    float ThinkX(float dt, float x);
}

// Vector3, which xLua configures like this
[GCOptimize, LuaCallCSharp]
public struct Vec3
{
    public float X, Y, Z;
    public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
    public float Length { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
    public static Vec3 operator -(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
}

// A struct of the game that nobody gave [GCOptimize]
[LuaCallCSharp]
public struct PlainVec
{
    public float X, Y, Z;
    public PlainVec(float x, float y, float z) { X = x; Y = y; Z = z; }
}

// RaycastHit has these fields and properties: nothing public but the properties, and no setter for the collider.
#if HIT_COPIED
[GCOptimize]
#endif
[LuaCallCSharp]
public struct Hit
{
    Vec3 m_Point, m_Normal;
    uint m_FaceID;
    float m_Distance;
    float m_U, m_V;
    int m_Collider;
    public Vec3 Point { get { return m_Point; } set { m_Point = value; } }
    public Vec3 Normal { get { return m_Normal; } set { m_Normal = value; } }
    public float Distance { get { return m_Distance; } set { m_Distance = value; } }
    public int TriangleIndex { get { return (int)m_FaceID; } }
    public int Collider { get { return m_Collider; } }
    public Hit(Vec3 point, Vec3 normal, float distance, int collider)
    {
        m_Point = point; m_Normal = normal; m_Distance = distance; m_Collider = collider; m_FaceID = 0; m_U = m_V = 0;
    }
}

// Transform
[LuaCallCSharp]
public class Thing
{
    public Vec3 Position { get; set; }
    public PlainVec Plain { get; set; }
    public string Name { get { return "enemy"; } }
    public void Translate(float x, float y, float z) { Vec3 p = Position; Position = new Vec3(p.X + x, p.Y + y, p.Z + z); }
    public float X { get { return Position.X; } }
    public void SetPosition(float x, float y, float z) { Position = new Vec3(x, y, z); }
    public void GetPosition(out float x, out float y, out float z) { Vec3 p = Position; x = p.X; y = p.Y; z = p.Z; }
    public float DistanceTo(Thing other) { return (Position - other.Position).Length; }
    // Animator.SetFloat and StringToHash, GameObject.CompareTag
    public void SetFloat(string name, float value) { m_Float = value; }
    public void SetFloat(int id, float value) { m_Float = value; }
    public static int StringToHash(string name) { return name.Length; }
    public bool CompareTag(string tag) { return tag.Length == 5; }
    float m_Float;
}

[LuaCallCSharp]
public class Label
{
    public string Text { get; set; }
}

[LuaCallCSharp]
public class HitArgs : EventArgs
{
    public int Amount { get; set; }
}

[LuaCallCSharp, GCOptimize]
public enum Mood { Calm, Angry }

// WaitForSeconds
[LuaCallCSharp]
public class WaitFor
{
    public readonly float Seconds;
    public WaitFor(float seconds) { Seconds = seconds; }
}

// MonoBehaviour.StartCoroutine and the engine's list behind it
[LuaCallCSharp]
public class Runner
{
    struct Running { public IEnumerator Routine; public float Wake; }
    readonly List<Running> m_Running = new List<Running>();
    float m_Time;

    public void StartCoroutine(IEnumerator routine) { m_Running.Add(new Running { Routine = routine }); }

    [BlackList]
    public void Update(float dt)
    {
        m_Time += dt;
        for (int i = m_Running.Count - 1; i >= 0; i--)
        {
            Running r = m_Running[i];
            if (r.Wake > m_Time) continue;
            if (!r.Routine.MoveNext()) { m_Running.RemoveAt(i); continue; }
            var wait = r.Routine.Current as WaitFor;
            r.Wake = wait == null ? 0 : m_Time + wait.Seconds;
            m_Running[i] = r;
        }
    }
}

[LuaCallCSharp]
public class World
{
    public Thing Player { get; } = new Thing();
    public Label Label { get; } = new Label();
    public event HitHandler Hit;
    public event HurtHandler Hurt, Closed;
    readonly List<Thing> m_Things = new List<Thing>();
    readonly HitArgs m_Args = new HitArgs();

    public Thing Spawn(int i)
    {
        var thing = new Thing { Position = new Vec3(i, i % 7, 0) };
        m_Things.Add(thing);
        return thing;
    }

    public void HitSome(int n)
    {
        for (int i = 0; i < n; i++)
        {
            m_Args.Amount = i;
            if (Hit != null) Hit(m_Things[i], m_Args);
            if (Hurt != null) Hurt(m_Things[i], i);
        }
    }

    public bool Raycast(Vec3 from, Vec3 direction, out Hit hit)
    {
        hit = new Hit(from, direction, 1, 5);
        return true;
    }

    public bool RaycastFrom(Thing from, float x, float y, float z, out float distance) { distance = 1; return true; }
    public Thing Fresh() { return new Thing(); }
    public int Sum(int[] numbers) { return numbers.Length; }
    public void TakeTable(LuaTable table) { }
    public void TakeObject(object o) { }
    public void Each(Action<int> f) { }

    // What a script uses besides: collections, enums, statics, delegates of C#, overloads, params, nullables, generics.
    public List<int> Numbers { get; } = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    public List<float> Floats { get; } = new List<float> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    public Dictionary<string, float> Costs { get; } = new Dictionary<string, float> { { "a", 1 }, { "b", 2 } };
    public Action<float> OnFloat { get; set; } = x => { };
    public List<Thing> Things { get { return m_Things; } }
    public Dictionary<string, int> Prices { get; } = new Dictionary<string, int> { { "a", 1 }, { "b", 2 } };
    public int[] Array { get; } = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    public Vec3[] Points { get; } = new Vec3[10];
    public Mood Mood { get; set; }
    public static int Add(int a, int b) { return a + b; }
    public Action<int> OnNumber { get; set; } = x => { };
    public int Pick(int x) { return x; }
    public string Pick(string x) { return x; }
    public int Many(params int[] x) { return x.Length; }
    public int? Maybe(int? x) { return x; }
    public Mood Next(Mood m) { return m == Mood.Calm ? Mood.Angry : Mood.Calm; }
    public object GetComponent(Type type) { return Player; }
    public long Ticks { get { return 5000000000L; } }
    public string Label2(int i) { return i % 2 == 0 ? "even" : "odd"; }
    [BlackList] public Thing At(int i) { return m_Things[i]; }
}

static class Game
{
    static readonly string[] s_Shared = { "calls", "move", "near", "events", "text", "coroutines", "timers", "bullets" };
    static readonly string[] s_Extra = { "behaviours", "names", "interface", "outs", "panel", "generator" };
    static string s_Dir;

#if ENABLE_IL2CPP
    [DllImport("__Internal")] static extern void il2cpp_gc_disable();
    [DllImport("__Internal")] static extern void il2cpp_gc_enable();
    [DllImport("__Internal")] static extern long il2cpp_gc_get_heap_size();
    [DllImport("__Internal")] static extern bool il2cpp_gc_is_incremental();
#else
    static void il2cpp_gc_disable() { }
    static void il2cpp_gc_enable() { }
    static long il2cpp_gc_get_heap_size() { return GC.GetTotalMemory(false); }
    static bool il2cpp_gc_is_incremental() { return false; }
#endif

    static long Allocated()
    {
#if ENABLE_IL2CPP
        return GC.GetTotalMemory(false);
#else
        return GC.GetAllocatedBytesForCurrentThread();
#endif
    }

    static LuaEnv NewEnv(World world, Runner runner)
    {
        var env = new LuaEnv();
        env.Global.Set("world", world);
        env.Global.Set("runner", runner);
        if (Environment.GetEnvironmentVariable("FRAME_JIT") == "off") env.DoString("if jit then jit.off() end"); // as on iOS
        env.DoString("function count() return collectgarbage('count') * 1024 end");
        return env;
    }

    sealed class Play
    {
        public readonly LuaEnv Env;
        public readonly CountFunction Count;
        readonly World m_World = new World();
        readonly Runner m_Runner = new Runner();
        readonly bool m_Normal, m_Calls, m_Behaviours, m_Interface, m_Outs, m_Generator;
        readonly TickFunction m_Tick;
        readonly LuaFunction m_Empty;
        readonly DamageFunction m_Damage;
        readonly List<LuaTable> m_Objects = new List<LuaTable>();
        readonly List<Action> m_Updates = new List<Action>();
        readonly List<IAi> m_Ais = new List<IAi>();
        readonly List<LuaTable> m_Scopes = new List<LuaTable>();
        readonly Label m_Plate = new Label();
        public float Sum;
        int m_Frames;

        public Play(string script, string parts)
        {
            Env = NewEnv(m_World, m_Runner);
            Env.DoString(File.ReadAllText(s_Dir + "/" + script + ".lua"), script + ".lua");
            var use = Env.Global.Get<Action<string>>("use");
            use(parts);
            m_Normal = script == "normal";
            m_Tick = Env.Global.Get<TickFunction>("frame");
            m_Empty = Env.Global.Get<LuaFunction>("empty");
            m_Damage = Env.Global.Get<DamageFunction>("damage");
            Count = Env.Global.Get<CountFunction>("count");
            LuaTable objects = Env.Global.Get<LuaTable>("objects");
            for (int i = 1; i <= 60; i++) m_Objects.Add(objects.Get<int, LuaTable>(i));
            var on = new HashSet<string>(parts.Split(' '));
            // The careful game has one call from C# in a frame.
            m_Calls = m_Normal && on.Contains("calls");
            m_Behaviours = m_Normal && on.Contains("behaviours");
            m_Interface = on.Contains("interface");
            m_Outs = on.Contains("outs");
            m_Generator = on.Contains("generator");

            if (m_Behaviours)
                for (int i = 0; i < 60; i++) Awake(i);
            if (m_Interface)
            {
                Env.DoString("ais = {} for i = 1, 20 do ais[i] = make_ai(i) end");
                LuaTable ais = Env.Global.Get<LuaTable>("ais");
                for (int i = 1; i <= 20; i++) m_Ais.Add(ais.Get<int, IAi>(i));
            }
        }

        // As in Examples/02_U3DScripting/LuaBehaviour.cs
        void Awake(int i)
        {
            LuaTable scope = Env.NewTable();
            using (LuaTable meta = Env.NewTable())
            {
                meta.Set("__index", Env.Global);
                scope.SetMetaTable(meta);
            }
            scope.Set("self", m_World.Player);
            Env.DoString("local turned = 0 function update() turned = turned + self.X end", "behaviour", scope);
            Action update;
            scope.Get("update", out update);
            m_Updates.Add(update);
            m_Scopes.Add(scope);
        }

        public void Frame()
        {
            const float dt = 1 / 60f;

            if (m_Calls)
                foreach (LuaTable o in m_Objects) m_Empty.Call(o, dt);
            if (m_Behaviours)
                foreach (Action update in m_Updates) update();

            m_Tick(dt);

            if (m_Interface)
            {
                int i = 0;
                foreach (IAi ai in m_Ais)
                {
                    Sum += ai.Hp;
                    Thing thing = m_World.At(i);
                    Sum += m_Normal ? ai.Think(dt, thing.Position) : ai.ThinkX(dt, thing.X);
                    // The name over the five that are near
                    if (m_Normal && i < 5) m_Plate.Text = ai.Name;
                    i++;
                }
            }
            if (m_Outs)
                for (int i = 0; i < 10; i++)
                {
                    int amount = 3;
                    float factor;
                    if (m_Damage(m_World.At(i), ref amount, out factor)) Sum += amount * factor;
                }
            if (m_Generator && m_Normal) m_Runner.Update(dt);
            if (++m_Frames % 60 == 0) Env.Tick();
        }
    }

    static double Bytes(int times, Action run)
    {
        GC.Collect();
        il2cpp_gc_disable();
        long start = Allocated();
        run();
        long bytes = Allocated() - start;
        il2cpp_gc_enable();
        return bytes / (double)times;
    }

    static double LuaBytes(LuaEnv env, CountFunction count, int times, Action run)
    {
        env.FullGc();
        env.StopGc();
        double start = count();
        run();
        double bytes = count() - start;
        env.RestartGc();
        env.FullGc();
        return bytes / times;
    }

    static void PerFrame(string script, string parts, int frames, out double managed, out double lua)
    {
        var play = new Play(script, parts);
        for (int i = 0; i < 600; i++) play.Frame(); // until every list has its size
        managed = Bytes(frames, () => { for (int i = 0; i < frames; i++) play.Frame(); });
        lua = LuaBytes(play.Env, play.Count, frames, () => { for (int i = 0; i < frames; i++) play.Frame(); });
    }

    static void BytesOf(string script, int frames)
    {
        double m0, l0, m, l;
        PerFrame(script, "", frames, out m0, out l0);
        Console.WriteLine("ROW\t{0}\tnothing\t{1:F1}\t{2:F1}", script, m0, l0);
        foreach (string[] parts in new[] { s_Shared, s_Extra })
            foreach (string part in parts)
            {
                PerFrame(script, part, frames, out m, out l);
                Console.WriteLine("ROW\t{0}\t{1}\t{2:F1}\t{3:F1}", script, part, m - m0, l - l0);
            }
        PerFrame(script, string.Join(" ", s_Shared), frames, out m, out l);
        Console.WriteLine("ROW\t{0}\tall shared\t{1:F1}\t{2:F1}", script, m, l);
        PerFrame(script, string.Join(" ", s_Shared) + " " + string.Join(" ", s_Extra), frames, out m, out l);
        Console.WriteLine("ROW\t{0}\tall\t{1:F1}\t{2:F1}", script, m, l);
    }

    static void Idioms(bool speed, string words)
    {
        const int N = 20000;
        LuaEnv env = NewEnv(new World(), new Runner());
        env.DoString(File.ReadAllText(s_Dir + "/idioms.lua"), "idioms.lua");
        var count = env.Global.Get<CountFunction>("count");
        Action<string, Action<int>> row = (name, loop) =>
        {
            loop(100);
            if (speed)
            {
                if (name.IndexOf(words, StringComparison.Ordinal) < 0) return;
                double best = double.MaxValue;
                for (int i = 0; i < 40; i++)
                {
                    double start = Now();
                    loop(5000);
                    best = Math.Min(best, (Now() - start) / 5);
                }
                Console.WriteLine("ROW\t{0}\t{1:F1}", name, best);
                return;
            }
            double managed = Bytes(N, () => loop(N));
            env.Tick();
            Console.WriteLine("ROW\t{0}\t{1:F0}\t{2:F0}", name, managed, LuaBytes(env, count, N, () => loop(N)));
            env.Tick();
        };
        LuaTable idioms = env.Global.Get<LuaTable>("idioms");
        for (int i = 1; i <= idioms.Length; i++)
        {
            LuaTable t = idioms.Get<int, LuaTable>(i);
            row(t.Get<int, string>(1), t.Get<int, Action<int>>(2));
        }

        LuaTable global = env.Global, self = global.Get<LuaTable>("self");
        LuaFunction update = global.Get<LuaFunction>("update"), nameOf = global.Get<LuaFunction>("name_of");
        var typed = global.Get<SelfFunction>("update");
        var makeName = global.Get<NameFunction>("make_name");
        var positionOf = global.Get<PositionFunction>("position_of");
        IAi ai = self.Cast<IAi>();
        IEnumerator generator = global.Get<GeneratorFunction>("empty_generator")();
        float sum = 0;
        object kept = null;
        row("C#: update.Call(self, dt), a LuaFunction", n => { for (int i = 0; i < n; i++) update.Call(self, 0.1f); });
        row("C#: update.Action(self, dt)", n => { for (int i = 0; i < n; i++) update.Action(self, 0.1f); });
        row("C#: typed(self, dt), a delegate", n => { for (int i = 0; i < n; i++) typed(self, 0.1f); });
        row("C#: update.Call(self), a LuaFunction", n => { for (int i = 0; i < n; i++) update.Call(self); });
        row("C#: update.Call(self, dt, i, i)", n => { for (int i = 0; i < n; i++) update.Call(self, 0.1f, i, i); });
        row("C#: (string)nameOf.Call()[0]", n => { for (int i = 0; i < n; i++) kept = nameOf.Call()[0]; });
        row("C#: makeName(i), a string of Lua", n => { for (int i = 0; i < n; i++) kept = makeName(i); });
        row("C#: positionOf(), a struct", n => { for (int i = 0; i < n; i++) sum += positionOf().X; });
        row("C#: Global.Get<SelfFunction>(\"update\"), known", n => { for (int i = 0; i < n; i++) kept = global.Get<SelfFunction>("update"); });
        row("C#: Global.Get<LuaFunction>(\"update\")", n => { for (int i = 0; i < n; i++) global.Get<LuaFunction>("update").Dispose(); });
        row("C#: Global.Get<LuaTable>(\"self\")", n => { for (int i = 0; i < n; i++) global.Get<LuaTable>("self").Dispose(); });
        row("C#: self.Get<float>(\"hp\")", n => { for (int i = 0; i < n; i++) sum += self.Get<float>("hp"); });
        row("C#: self.Set(\"hp\", 1f)", n => { for (int i = 0; i < n; i++) self.Set("hp", 1f); });
        row("C#: self.Get<string>(\"name\")", n => { for (int i = 0; i < n; i++) kept = self.Get<string>("name"); });
        row("C#: ai.Hp, an interface", n => { for (int i = 0; i < n; i++) sum += ai.Hp; });
        row("C#: ai.Name, an interface", n => { for (int i = 0; i < n; i++) kept = ai.Name; });
        row("C#: ai.Think(dt, position), an interface", n => { for (int i = 0; i < n; i++) sum += ai.Think(0.1f, new Vec3(1, 2, 3)); });
        row("C#: generator.MoveNext(), Current", n => { for (int i = 0; i < n; i++) { generator.MoveNext(); kept = generator.Current; } });
        GC.KeepAlive(kept);
    }

    sealed class Node { public Node Left, Right; public float A, B, C, D; }
    static Node Tree(int depth) { return depth == 0 ? null : new Node { Left = Tree(depth - 1), Right = Tree(depth - 1) }; }

    // What the rest of the game keeps: C# objects in trees of 1 MB, and the same Lua file so many times.
    static object[] Ballast(LuaEnv env, int copies, int megabytes)
    {
        var held = new object[megabytes + 1];
        for (int i = 0; i < megabytes; i++) held[i] = Tree(14); // 16,383 objects of 48 bytes, 64 with IL2CPP
        if (copies > 0)
        {
            byte[] chunk = File.ReadAllBytes(Environment.GetEnvironmentVariable("FRAME_BALLAST"));
            env.DoString("ballast = {}");
            LuaTable list = env.Global.Get<LuaTable>("ballast");
            for (int i = 1; i <= copies; i++) list.Set(i, env.DoString(chunk, "@ballast.lua")[0]);
        }
        return held;
    }

    static double Now() { return Stopwatch.GetTimestamp() * 1e6 / Stopwatch.Frequency; }

    static void Times(string script, string mode, int frames, int copies, int megabytes, string parts)
    {
        var play = new Play(script, parts == "" ? string.Join(" ", s_Shared) : parts == "all" ? string.Join(" ", s_Shared) + " " + string.Join(" ", s_Extra) : parts);
        LuaEnv env = play.Env;
        object[] held = Ballast(env, copies, megabytes);
        for (int i = 0; i < 300; i++) play.Frame();
        env.FullGc();
        env.FullGc();
        GC.Collect();
        // Counts the collections of Lua: an object that dies in each one.
        env.DoString("cycles = 0 local function again() local p if newproxy then p = newproxy(true) getmetatable(p).__gc = function() cycles = cycles + 1 again() end"
            + " else setmetatable({}, { __gc = function() cycles = cycles + 1 again() end }) end end again()");
        string[] how = mode.Split(':');
        int step = 0;
        double budget = 0;
        if (how[0] == "generational") env.DoString("collectgarbage('generational')");
        else if (how[0] == "pause") env.GcPause = int.Parse(how[1]);
        else if (how[0] == "step") { env.StopGc(); step = int.Parse(how[1]); }
        else if (how[0] == "budget") { env.StopGc(); budget = double.Parse(how[1]); }
        else if (how[0] == "off") env.StopGc();
        else if (how[0] != "default") throw new ArgumentException(mode);

        var times = new double[frames];
        // FRAME_TOP=n: the n longest frames, with the collections of C#, the change of Lua's heap in KB and the Lua collections in them
        int top = int.Parse(Environment.GetEnvironmentVariable("FRAME_TOP") ?? "0");
        var notes = new List<KeyValuePair<double, string>>();
        int before = GC.CollectionCount(0);
        double lua = play.Count(), most = lua, inSteps = 0;
        for (int i = 0; i < frames; i++)
        {
            int c0 = top > 0 ? GC.CollectionCount(0) : 0, l0 = top > 0 ? env.Global.Get<int>("cycles") : 0;
            double k0 = top > 0 ? play.Count() : 0;
            double start = Now();
            play.Frame();
            if (step > 0 || budget > 0)
            {
                double s = Now();
                if (step > 0) env.GcStep(step);
                else while (Now() - s < budget && !env.GcStep(1)) { }
                inSteps += Now() - s;
            }
            times[i] = Now() - start;
            if (top > 0)
                notes.Add(new KeyValuePair<double, string>(times[i], string.Format("TOP\tframe {0}\t{1:F0} us\tC# {2}\tLua {3:F0} KB\tcycles {4}", i, times[i],
                    GC.CollectionCount(0) - c0, (play.Count() - k0) / 1024, env.Global.Get<int>("cycles") - l0)));
            if (i % 16 == 0) most = Math.Max(most, play.Count());
        }
        int collections = GC.CollectionCount(0) - before;
        notes.Sort((x, y) => y.Key.CompareTo(x.Key));
        for (int i = 0; i < top && i < notes.Count; i++) Console.WriteLine(notes[i].Value);
        double total = 0;
        foreach (double t in times) total += t;
        var sorted = (double[])times.Clone();
        Array.Sort(sorted);
        double median = sorted[frames / 2];
        int slow = 0;
        foreach (double t in times) if (t > median + 1000) slow++;
        // script, C# collector, Lua mode, copies, MB, mean, median, p99, p99.9, longest, frames 1 ms over, C# collections, C# heap KB, Lua collections, Lua KB before, most, us in steps
        Console.WriteLine("ROW\t{0}\t{1}\t{2}\t{3}\t{4}\t{5:F0}\t{6:F0}\t{7:F0}\t{8:F0}\t{9:F0}\t{10}\t{11}\t{12}\t{13}\t{14:F0}\t{15:F0}\t{16:F0}", script,
            il2cpp_gc_is_incremental() ? "incremental" : "whole", mode, copies, megabytes, total / frames, median, sorted[frames * 99 / 100], sorted[frames * 999 / 1000],
            sorted[frames - 1], slow, collections, il2cpp_gc_get_heap_size() / 1024, env.Global.Get<int>("cycles"), lua / 1024, most / 1024, inSteps / frames);
        GC.KeepAlive(held);
    }

    static void Collect(int copies, int megabytes)
    {
        var play = new Play("normal", string.Join(" ", s_Shared));
        object[] held = Ballast(play.Env, copies, megabytes);
        var lua = new List<double>();
        var managed = new List<double>();
        play.Env.FullGc();
        for (int i = 0; i < 15; i++)
        {
            for (int k = 0; k < 30; k++) play.Frame();
            double start = Now();
            play.Env.FullGc();
            lua.Add(Now() - start);
            start = Now();
            GC.Collect();
            managed.Add(Now() - start);
        }
        lua.Sort();
        managed.Sort();
        // copies, MB, C# heap KB, C# us, Lua KB, Lua us
        Console.WriteLine("ROW\t{0}\t{1}\t{2}\t{3:F0}\t{4:F0}\t{5:F0}", copies, megabytes, GC.GetTotalMemory(false) / 1024, managed[7], play.Count() / 1024, lua[7]);
        GC.KeepAlive(held);
    }

    public static void Run()
    {
        s_Dir = Environment.GetEnvironmentVariable("FRAME_DIR");
        string text = Environment.GetEnvironmentVariable("FRAME_ARGS");
        if (string.IsNullOrEmpty(text)) return; // the run after the build
        string[] a = text.Split(' ');
        if (a[0] == "bytes") BytesOf(a[1], a.Length > 2 ? int.Parse(a[2]) : 1200);
        else if (a[0] == "idioms") Idioms(false, "");
        else if (a[0] == "speed") Idioms(true, string.Join(" ", a, 1, a.Length - 1));
        else if (a[0] == "times") Times(a[1], a[2], int.Parse(a[3]), int.Parse(a[4]), int.Parse(a[5]), string.Join(" ", a, 6, a.Length - 6));
        else if (a[0] == "collect") Collect(int.Parse(a[1]), int.Parse(a[2]));
        else throw new ArgumentException(text);
    }
}
