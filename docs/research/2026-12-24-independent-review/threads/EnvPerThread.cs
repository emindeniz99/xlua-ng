using System;
using System.Threading;
using XLua;
public static class T {
    static void One() {
        var env = new LuaEnv();
        for (int i = 0; i < 200; i++)
            env.DoString("assert(CS.System.Math.Abs(-2) == 2); local l = CS.System.Collections.Generic.List(CS.System.Int32)(); l:Add(1); local s = CS.System.Text.StringBuilder(); s:Append('x'); assert(s:ToString() == 'x')");
        env.Dispose();
    }
    public static int Main(string[] a) {
        int n = int.Parse(a[0]);
        for (int round = 0; round < 20; round++) {
            var ts = new Thread[n]; int failed = 0;
            for (int i = 0; i < n; i++) { ts[i] = new Thread(() => { try { One(); } catch (Exception e) { Interlocked.Increment(ref failed); Console.WriteLine(e.Message.Split('\n')[0]); } }); ts[i].Start(); }
            foreach (var t in ts) t.Join();
            if (failed > 0) { Console.WriteLine("FAILED round " + round); return 1; }
        }
        Console.WriteLine("ok"); return 0;
    }
}
