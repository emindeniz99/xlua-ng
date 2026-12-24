using System; using System.Collections.Generic; using System.Threading; using XLua;
// Instance members of generated bindings find their environment through the call that reads self:
// coroutines, several environments in turn, one environment per thread, a disposed environment
// whose address the next one may get, and calls from __gc while an environment closes.
[CSharpCallLua] public delegate void IntEv(int v);
[LuaCallCSharp] public class Obj {
  public static int Closed;
  public int F; public int P { get; set; } public string Name { get; set; }
  public event IntEv Ev;
  public Obj Self() { return this; }
  public int Add(int a) { return F + a; }
  public double Mix(int a, double b, bool c) { return F + a + b + (c ? 1 : 0); }
  public string Join(string s, Obj other) { return Name + s + (other == null ? "nil" : other.Name); }
  public List<int> List() { return new List<int> { F, P }; }
  public void Fire(int v) { if (Ev != null) Ev(v); }
  public void AtClose(int v) { Interlocked.Add(ref Closed, v); }
}
[LuaCallCSharp] public struct Pt { public int X, Y; public int Sum() { return X + Y; } public int Scale(int k) { return (X + Y) * k; } }
public static class Fixture {
  const string Body = @"
    local o, tag = ...
    local out = {}
    local function put(v) out[#out + 1] = tostring(v) end
    put(o:Self() == o) put(o:Add(1)) put(o:Mix(1, 2.5, true)) put(o:Join('-', o)) put(o:Join('-', nil))
    o.P = o.P + 1 put(o.P) put(o.F) put(o.Name) put(o:List().Count)
    local seen = 0
    local function h(v) seen = seen + v end
    o:Ev('+', h) o:Fire(5) o:Ev('-', h) o:Fire(7) put(seen)
    local co = coroutine.wrap(function(x)
      put(x:Self() == o) put(x:Add(2))
      local inner = coroutine.wrap(function() coroutine.yield(x:Mix(1, 1, false)) x.P = x.P + 10 return x.P end)
      put(inner()) coroutine.yield() put(inner()) return x:Join('+', x:Self())
    end)
    co(o) put(co())
    put(select(2, pcall(o.Add, nil, 1)) ~= nil) put(pcall(o.Add, o, 'x'))
    put(pcall(o.Add, {}, 1)) put(pcall(function() return o.Add(tag, 1) end))
    local pt = CS.Pt() pt.X = 3 pt.Y = 4 put(pt:Sum()) put(pt:Scale(2))
    return table.concat(out, ' ')";
  static string Use(LuaEnv env, Obj o, string tag) {
    try { var f = env.LoadString(Body, "body"); var r = f.Call(o, tag); f.Dispose(); return tag + ": " + r[0]; }
    catch (Exception e) { return tag + ": EXC " + e.GetType().Name + " " + e.Message.Split('\n')[0]; }
  }
  public static void Run(LuaEnv a) {
    var oa = new Obj { F = 10, P = 1, Name = "a" };
    Console.WriteLine(Use(a, oa, "one environment"));
    var b = new LuaEnv(); var c = new LuaEnv();
    var ob = new Obj { F = 20, P = 2, Name = "b" }; var oc = new Obj { F = 30, P = 3, Name = "c" };
    foreach (var turn in new[] { "a", "b", "a", "c", "b", "c", "a" })
      Console.WriteLine(turn == "a" ? Use(a, oa, "turn a") : turn == "b" ? Use(b, ob, "turn b") : Use(c, oc, "turn c"));
    // the same object in two environments: each has its own userdata of it
    Console.WriteLine(Use(b, oa, "a's object in b")); Console.WriteLine(Use(a, oa, "a's object in a"));
    // a call from one environment into C# that calls the other environment, and back
    b.Global.Set("other", (Func<int, int>)(x => Convert.ToInt32(a.LoadString("local o, x = ... return o:Add(x)").Call(oa, x)[0])));
    Console.WriteLine("nested: " + b.LoadString("local o = ... return o:Add(other(o:Add(1)))").Call(ob)[0]);
    // one environment per thread, at the same time
    var results = new string[4]; var threads = new List<Thread>();
    for (int t = 0; t < 4; t++) {
      int id = t;
      var th = new Thread(() => {
        try {
          using (var env = new LuaEnv()) {
            var o = new Obj { F = id, P = 0, Name = "t" + id };
            var f = env.LoadString(@"local o, n = ... local s = 0
              for i = 1, n do if o:Self() ~= o then error('another object') end s = s + o:Add(i) + o:Mix(1, 0.5, true) o.P = o.P + 1 end
              return s, o.P");
            var r = f.Call(o, 200000); f.Dispose();
            double want = 0; for (int i = 1; i <= 200000; i++) want += id + i + id + 1 + 0.5 + 1;
            results[id] = (Convert.ToDouble(r[0]) == want && Convert.ToInt32(r[1]) == 200000 && o.P == 200000) ? "ok" : "WRONG " + r[0] + " " + r[1];
          }
        } catch (Exception e) { results[id] = "EXC " + e.GetType().Name + " " + e.Message.Split('\n')[0]; }
      });
      threads.Add(th); th.Start();
    }
    foreach (var th in threads) if (!th.Join(120000)) Console.WriteLine("THREAD HUNG");
    Console.WriteLine("four threads: " + string.Join(" ", results));
    // calls from __gc while the environment closes
    c.LoadString("local o = ... local t = setmetatable({}, {__gc = function() o:AtClose(o:Add(1)) o.P = o.P + 100 end}) keep = t").Call(oc);
    int before = oc.P; c.Dispose();
    Console.WriteLine("closing: AtClose got " + Obj.Closed + ", P grew by " + (oc.P - before));
    // new environments after a disposed one: an address may come back
    b.Dispose();
    for (int i = 0; i < 6; i++) {
      var d = new LuaEnv(); var od = new Obj { F = 40 + i, P = i, Name = "d" + i };
      Console.WriteLine(Use(d, od, "after dispose " + i)); Console.WriteLine(Use(a, oa, "and a"));
      if (i % 2 == 0) d.Dispose();
    }
    GC.Collect(); GC.WaitForPendingFinalizers(); a.Tick();
    Console.WriteLine(Use(a, oa, "last"));
  }
}
