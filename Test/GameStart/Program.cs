using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using XLua;

// One part of a game's start in a process of its own, so that a first call is a first call. The environment names it:
// GAMESTART_DIR the folder of inputs.py, GAMESTART_STEP the step, GAMESTART_BYTES=1 counts bytes with the collector off
// in place of time. A line for each measurement: name, microseconds, managed KB allocated, managed KB kept, KB that
// malloc holds more (Lua and libil2cpp), KB of Lua's own heap, the median of later runs in microseconds.
[CSharpCallLua]
public delegate double TickFunction(double seconds);

[CSharpCallLua]
public delegate string TextFunction(string text);

static class Game
{
    [DllImport("__Internal")] static extern void il2cpp_gc_disable();
    [DllImport("__Internal")] static extern void il2cpp_gc_enable();

    [StructLayout(LayoutKind.Sequential)]
    struct Mallinfo { public UIntPtr Arena, Ordblks, Smblks, Hblks, Hblkhd, Usmblks, Fsmblks, Uordblks, Fordblks, Keepcost; }
    [DllImport("libc.so.6")] static extern Mallinfo mallinfo2();

    static bool bytes;
    static object keep;
    static LuaEnv env;

    static long Native()
    {
        Mallinfo m = mallinfo2();
        return (long)((ulong)m.Uordblks + (ulong)m.Hblkhd);
    }

    // IL2CPP's collector takes what an old stack frame left behind for a reference: write over it first.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static long Heap()
    {
        Overwrite(500);
        GC.GetTotalMemory(true);
        return GC.GetTotalMemory(true);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static decimal Overwrite(int depth)
    {
        decimal a = depth, b = a * 2, c = b * 3, d = c * 5;
        return depth == 0 ? 0 : Overwrite(depth - 1) + a + b + c + d;
    }

    static void Measure(string name, int repeat, Func<object> run)
    {
        keep = null;
        long heap = Heap(), native = Native(), lua = env == null ? 0 : env.Memroy;
        if (bytes) il2cpp_gc_disable();
        long allocated = GC.GetTotalMemory(false), start = Stopwatch.GetTimestamp();
        keep = run();
        long end = Stopwatch.GetTimestamp();
        allocated = bytes ? GC.GetTotalMemory(false) - allocated : 0;
        if (bytes) il2cpp_gc_enable();
        native = Native() - native;
        lua = (env == null ? 0 : env.Memroy) - lua;
        long kept = Heap() - heap;
        var later = new List<double>();
        for (int i = 0; i < repeat; i++)
        {
            long t = Stopwatch.GetTimestamp();
            object result = run();
            later.Add((Stopwatch.GetTimestamp() - t) * 1e6 / Stopwatch.Frequency);
            GC.KeepAlive(result);
        }
        later.Sort();
        Console.WriteLine(string.Join("\t", new[] { "STEP", name, ((end - start) * 1e6 / Stopwatch.Frequency).ToString("F1"), (allocated / 1024.0).ToString("F1"),
            (kept / 1024.0).ToString("F1"), (native / 1024.0).ToString("F1"), lua.ToString(), later.Count > 0 ? later[later.Count / 2].ToString("F2") : "-" }));
    }

    public static void Run()
    {
        string dir = Environment.GetEnvironmentVariable("GAMESTART_DIR");
        string[] step = Environment.GetEnvironmentVariable("GAMESTART_STEP").Split(' ');
        bytes = Environment.GetEnvironmentVariable("GAMESTART_BYTES") == "1";
        string variant = step.Length > 1 ? step[1] : "";
        Native();

        if (step[0] == "env")
        {
            Measure("new LuaEnv", 0, () => env = new LuaEnv());
            var first = env;
            Measure("new LuaEnv again", 20, () => new LuaEnv());
            GC.KeepAlive(first);
            return;
        }

        env = new LuaEnv();

        if (step[0] == "dump")
        {
            env.Global.Set("dir", dir);
            env.DoString("local f = assert(loadfile(dir .. '/game.lua')) for name, strip in pairs({ ['/game.luac'] = false, ['/game-stripped.luac'] = true }) do"
                + " local out = assert(io.open(dir .. name, 'wb')) out:write(string.dump(f, strip)) out:close() end");
        }
        else if (step[0] == "types")
        {
            Type[] all = variant == "Marked" ? Marked.All.Types : Plain.All.Types;
            var names = new StringBuilder();
            foreach (Type t in all) names.Append(t.Name).Append(' ');
            env.Global.Set("names", names.ToString());
            env.DoString("function reach() types = {} for n in names:gmatch('%a+') do types[#types + 1] = CS." + variant + "[n] end end"
                + " function use() local n = 0 for i = 1, #types do local o = types[i].Create(i) o.X = i o:Move(1, 2) n = n + o:Damage(3) + o.Hp end return n end");
            LuaFunction reach = env.Global.Get<LuaFunction>("reach"), use = env.Global.Get<LuaFunction>("use");
            Measure("reach 50 types, " + variant, 0, () => { reach.Call(); return null; });
            Measure("first use of 50 types, " + variant, 20, () => { use.Call(); return null; });
        }
        else if (step[0] == "load")
        {
            byte[] chunk = File.ReadAllBytes(dir + "/" + (variant == "source" ? "game.lua" : variant == "bytecode" ? "game.luac" : "game-stripped.luac"));
            LuaFunction f = null;
            Measure("load " + variant, 5, () => f = env.LoadString<LuaFunction>(chunk, "@game.lua"));
            Measure("run after load " + variant, 5, () => f.Call());
        }
        else if (step[0] == "calls")
        {
            env.DoString("function tick(seconds) return seconds * 2 end function text(s) return s .. '!' end");
            TickFunction tick = null;
            TextFunction text = null;
            Measure("get a delegate", 0, () => tick = env.Global.Get<TickFunction>("tick"));
            Measure("first call, a number", 1000, () => { tick(0.5); return null; });
            Measure("get another delegate", 0, () => text = env.Global.Get<TextFunction>("text"));
            Measure("first call, a string", 1000, () => text("hello"));
            Measure("second DoString", 100, () => env.DoString("return 1"));
            Measure("first print", 0, () => { env.DoString("print('x')"); return null; });
        }
        else
            throw new ArgumentException(step[0]);
    }
}
