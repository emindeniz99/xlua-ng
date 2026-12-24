using System; using System.Threading; using System.Collections.Generic; using XLua;
[LuaCallCSharp] public class Box { public int V; public int Get() { return V; } public static int Twice(int a) { return a * 2; } public Box Me() { return this; } }
public static class R {
    static int Check(LuaEnv env, int tag) {
        // main thread, a coroutine, and a C# object of this env through both
        var r = env.DoString("local tag = ...; local b = CS.Box(); b.V = tag; local co = coroutine.wrap(function() local c = CS.Box(); c.V = tag + 1; coroutine.yield(c:Get() + b:Me():Get()); return CS.Box.Twice(tag) end); local x = co(); local y = co(); return b:Get(), x, y", "chunk");
        return 0;
    }
    public static int Main(string[] a) {
        int bad = 0;
        // 1. dispose and create in turns: an address of a closed main state can become a state or a thread of the next env
        var live = new List<LuaEnv>();
        for (int i = 0; i < 300; i++) {
            var e1 = new LuaEnv(); var e2 = new LuaEnv();
            var f1 = e1.LoadString("local tag, _, _ = ... local b = CS.Box() b.V = tag local t = {} for i = 1, 30 do t[i] = coroutine.create(function() coroutine.yield(b:Get() + CS.Box.Twice(i)) end) end local s = 0 for i = 1, 30 do local _, v = coroutine.resume(t[i]) s = s + v end return s");
            var f2 = e2.LoadString("local tag = ... local b = CS.Box() b.V = tag return b:Me():Get() + CS.Box.Twice(tag)");
            int want1 = 30 * i + 2 * (30 * 31 / 2);
            if (Convert.ToInt32(f1.Call(i)[0]) != want1) { bad++; Console.WriteLine("e1 wrong at " + i); }
            if (Convert.ToInt32(f2.Call(i)[0]) != 3 * i) { bad++; Console.WriteLine("e2 wrong at " + i); }
            f1.Dispose(); f2.Dispose(); GC.Collect(); GC.WaitForPendingFinalizers();
            e1.Dispose();                      // e1 was not the last one used; now use e2 again, then close it too
            var g = e2.LoadString("local tag = ... local s = 0 for i = 1, 20 do local co = coroutine.wrap(function() local b = CS.Box() b.V = tag return b:Get() end) s = s + co() end return s");
            if (Convert.ToInt32(g.Call(i)[0]) != 20 * i) { bad++; Console.WriteLine("e2 coroutine wrong at " + i); }
            g.Dispose(); GC.Collect(); GC.WaitForPendingFinalizers();
            if (i % 3 == 0) live.Add(e2); else e2.Dispose();
        }
        // 2. a __gc function that calls C# while its env closes, with another env used last
        for (int i = 0; i < 50; i++) {
            var e1 = new LuaEnv(); var e2 = new LuaEnv();
            e1.DoString("G = {} for i = 1, 50 do G[i] = setmetatable({}, {__gc = function() local b = CS.Box() b.V = 1 assert(b:Get() + CS.Box.Twice(2) == 5) COUNT = (COUNT or 0) + 1 end}) end");
            e2.DoString("local b = CS.Box() assert(CS.Box.Twice(4) == 8)");
            try { e1.Dispose(); } catch (Exception e) { bad++; Console.WriteLine("dispose with __gc: " + e.Message.Split('\n')[0]); }
            e2.DoString("local b = CS.Box() b.V = 3 assert(b:Get() == 3)");
            e2.Dispose();
        }
        foreach (var e in live) { e.DoString("local b = CS.Box() b.V = 9 assert(b:Get() == 9)"); e.Dispose(); }
        // 3. envs of several threads created and closed while others call
        int failed = 0;
        var ts = new Thread[6];
        for (int k = 0; k < ts.Length; k++) { ts[k] = new Thread(() => { try { for (int i = 0; i < 60; i++) { var e = new LuaEnv(); var f = e.LoadString("local tag = ... local s = 0 for i = 1, 200 do local b = CS.Box() b.V = tag s = s + b:Get() + CS.Box.Twice(1) end local co = coroutine.wrap(function() local c = CS.Box() c.V = 5 return c:Get() end) return s + co()"); int v = Convert.ToInt32(f.Call(i)[0]); if (v != 200 * (i + 2) + 5) Interlocked.Increment(ref failed); f.Dispose(); e.Dispose(); } } catch (Exception ex) { Interlocked.Increment(ref failed); Console.WriteLine(ex.Message.Split('\n')[0]); } }); ts[k].Start(); }
        foreach (var t in ts) t.Join();
        if (failed > 0) { bad++; Console.WriteLine("threads failed " + failed); }
        Console.WriteLine(bad == 0 ? "ok" : "BAD " + bad);
        return bad;
    }
}
