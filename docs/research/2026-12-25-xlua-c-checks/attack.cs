using System; using System.Collections.Generic; using XLua;
[GCOptimize, LuaCallCSharp] public struct Small { public int a; }
[GCOptimize, LuaCallCSharp] public struct Vec { public float x, y, z; public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public float Sum() { return x + y + z; } public static Vec operator +(Vec a, Vec b) { return new Vec(a.x + b.x, a.y + b.y, a.z + b.z); } }
[GCOptimize, LuaCallCSharp] public struct Big { public double a, b, c, d; public int e; public double Sum() { return a + b + c + d + e; } }
[CSharpCallLua] public interface IThing { int Power(int x); string name { get; set; } }
[LuaCallCSharp] public class Real : IThing { public int Power(int x) { return x; } public string name { get; set; } }
[LuaCallCSharp] public class Unit { public int hp = 5; public string title = "t"; public int[] ints = { 1, 2, 3 }; public Vec[] vecs = new Vec[2]; public string[] texts = { "a" }; public int[,] grid = new int[2, 2]; public List<int> list = new List<int> { 1, 2 }; public Vec pos; public Big big;
  public float Take(Vec v) { return v.Sum(); } public double TakeBig(Big b) { return b.Sum(); } public int TakeSmall(Small s) { return s.a; } public void RefBig(ref Big b) { b.e++; } public int Ask(IThing t) { return t.Power(2); } public int Add(int x) { hp += x; return hp; } public Func<int, int> saved; public int Call(Func<int, int> f) { saved = f; return f(1); } }
[CSharpCallLua] public delegate int IntFn(int a);
public static class Fixture {
  public static Unit U = new Unit();
  static readonly string Code = @"
    local U, n = CS.Fixture.U, 0
    local gm = getmetatable
    local vals = { ['nil']=false, num=1, str='x', tab={}, fn=rawlen, file=io.stdout, co=coroutine.create(print), unit=U, vec=CS.Vec(1,2,3), small=CS.Small(), big=CS.Big(), list=U.list, ints=U.ints, class=CS.Unit, real=CS.Real(), typ=typeof(CS.Unit) }
    vals.vecs, vals.grid, vals.type = U.vecs, U.grid, CS.System.Type
    local names = {} for k in pairs(vals) do names[#names+1] = k end table.sort(names)
    local ok, bad = 0, {}
    local function T(f, ...) local r, e = pcall(f, ...) if r then ok = ok + 1 else bad[#bad+1] = tostring(e) end return r, e end
    local function round()
      for _, a in ipairs(names) do local A = vals[a]
        for _, m in ipairs{'Take','TakeBig','TakeSmall','RefBig','Ask','Add','Call'} do T(U[m], U, A) T(U[m], A, A) T(U[m]) end
        for _, k in ipairs{'hp','title','pos','big','ints','name','x','a','Item',0,1,-1,2^40,1.5,-2^31,'Length'} do T(function() return A[k] end) T(function() A[k] = vals[names[(#k ..'' ~= '' and 3) or 1]] end) end
        for _, b in ipairs(names) do local B = vals[b]
          T(function() return A + B end) T(function() return A == B end) T(function() U.pos = A U.big = B end) T(function() A[1] = B end) T(function() return A[B] end)
          T(xlua.cast, A, B) if a ~= 'fn' then T(function() return A(B) end) end
          local ma, mb = gm(A), gm(B)
          if type(ma) == 'table' and type(mb) == 'table' then
            for _, e in ipairs{'__index','__newindex','__add','__call','__tostring','__len','__pairs'} do local f = rawget(mb, e) if f then T(f, A, 'x') T(f, A, 1, A) T(f, A, B) T(f) end end
          end
        end
      end
    end
    local len = {} vals.str = 'x' names = names
    local function rnd2() local okk = pcall(round) end
    for k in pairs{} do end
    local r, e = pcall(function() local save = {} round() end) if not r then print('round', e) end
    -- a struct's metatable that says another type
    local v, s, b = CS.Vec(1,2,3), CS.Small(), CS.Big()
    local mv, ms, mb, mu = gm(v), gm(s), gm(b), gm(U)
    local iv, is, ib, iu = mv[1], ms[1], mb[1], mu[1]
    for _, id in ipairs{iv, is, ib, iu, -1, 0, 1, 2, 3, 2^31, 1e300, 'x', 7.5} do
      for _, m in ipairs{mv, ms, mb, mu} do local old = m[1] m[1] = id
        for _, x in ipairs{v, s, b, U} do T(U.Take, U, x) T(U.TakeBig, U, x) T(U.TakeSmall, U, x) T(U.RefBig, U, x) T(function() U.big = x end) T(function() return x + x end) T(function() return x.x, x.a end) T(function() U.vecs[0] = x end) T(tostring, x) end
        collectgarbage() m[1] = old end end
    print('take ' .. U:Take(CS.Vec(1,2,3)) .. ' hp ' .. type(U.hp))
    -- casts
    print('cast ' .. try(function() return tostring(xlua.cast(U, typeof(CS.IThing))) end))
    local c = CS.Real() xlua.cast(c, typeof(CS.IThing)) print('cast real ' .. try(function() return tostring(c:Power(3)) end))
    U.ints = CS.Real and CS.Unit().ints
    for _, i in ipairs{-1, 3, 2^31, 2^32, -2^63, 2^53} do print('index ' .. tostring(i) .. ' ' .. try(function() return tostring(U.ints[i]) end) .. ' / ' .. try(function() U.ints[i] = 1 return 'written' end) .. ' / ' .. try(function() return tostring(U.vecs[i]) end)) end
    -- finalizers called by hand, then the object is used
    local x = CS.Unit() gm(x).__gc(x) print('after __gc ' .. try(function() return tostring(x.hp) end))
    gm(v).__gc = function() end
    local cnt = {} for _, m in ipairs(bad) do m = m:gsub('%d+','N'):sub(1,60) cnt[m] = (cnt[m] or 0) + 1 end
    local k = 0 for _ in pairs(cnt) do k = k + 1 end print('calls ' .. ok + #bad .. ' errors ' .. #bad .. ' kinds ' .. k)
  ";
  static void Try(string what, Action a) { try { a(); Host.P(what + " ok"); } catch (Exception e) { Host.P(what + " " + e.GetType().Name + ": " + e.Message.Split('\n')[0]); } }
  public static void Run(LuaEnv env) {
    for (int i = 0; i < 2; i++) { Host.Lua(env, Code); U = new Unit(); GC.Collect(); GC.WaitForPendingFinalizers(); env.Tick(); }
    // delegates and an interface whose env was closed
    var other = new LuaEnv(); other.DoString("function f(a) return a + 1 end t = { Power = function(self, x) return x end, name = 'n' }");
    var fn = other.Global.Get<IntFn>("f"); var thing = other.Global.Get<IThing>("t"); var table = other.Global.Get<LuaTable>("t"); var lf = other.Global.Get<LuaFunction>("f");
    Try("open", () => { fn(1); thing.Power(1); });
    Try("dispose", () => other.Dispose()); Try("dispose forced", () => other.Dispose(false));
    Try("delegate", () => fn(1)); Try("interface", () => thing.Power(1)); Try("getter", () => Host.P(thing.name)); Try("table", () => table.Get<int>("x")); Try("path", () => table.GetInPath<int>("a.b")); Try("function", () => lf.Call(1)); Try("table dispose", () => table.Dispose());
    var again = new LuaEnv(); Try("delegate beside a new env", () => fn(1)); Try("table beside a new env", () => table.Get<int>("Power"));
    Try("push dead delegate", () => env.Global.Set("dead", fn)); Try("push dead interface", () => env.Global.Set("deadt", thing)); Try("push dead table", () => env.Global.Set("deadl", table));
    Host.Lua(env, "return try(function() return dead(1) end), try(function() return deadt:Power(1) end)");
    var third = new LuaEnv(); third.DoString("function f(a) return a end t = { Power = function(self, x) return x end, name = 'n', a = { b = 1 } }");
    var th = third.Global.Get<IThing>("t"); var tb = third.Global.Get<LuaTable>("t"); var f3 = third.Global.Get<LuaFunction>("f");
    Try("3 dispose", () => third.Dispose()); Try("3 interface", () => th.Power(1)); Try("3 getter", () => Host.P(th.name)); Try("3 table", () => tb.Get<string>("name")); Try("3 path", () => tb.GetInPath<int>("a.b")); Try("3 set", () => tb.Set("name", 1)); Try("3 function", () => f3.Call(1)); Try("3 env", () => third.DoString("return 1")); Try("3 table dispose", () => tb.Dispose()); Try("3 twice", () => third.Dispose());
    // a delegate made in one env, called from a second one
    Host.Lua(again, "function g(a) return a * 2 end"); var g = again.Global.Get<IntFn>("g"); env.Global.Set("g", g); Host.Lua(env, "return g(4), coroutine.wrap(function() return g(5) end)()");
    Host.Lua(env, "return CS.System.Type.GetType('System.Environment'):GetMethod('get_ProcessId'):Invoke(nil, nil) ~= nil");
    // tables released on another thread while the main thread reads and ticks
    var threads = new System.Threading.Thread[2]; bool stop = false; var q = new System.Collections.Concurrent.ConcurrentQueue<LuaTable>();
    for (int i = 0; i < 2; i++) { threads[i] = new System.Threading.Thread(() => { while (!stop) { LuaTable t; if (q.TryDequeue(out t)) t = null; GC.Collect(0); } }); threads[i].Start(); }
    env.DoString("kept = { a = { b = 7 } }"); var kept = env.Global.Get<LuaTable>("kept"); long sum = 0; var until = DateTime.UtcNow.AddSeconds(4); int rounds = 0;
    while (DateTime.UtcNow < until) { var t = env.NewTable(); t.Set("v", rounds); sum += t.Get<int>("v") - rounds + kept.GetInPath<int>("a.b") - 7; q.Enqueue(t); t = null; if (++rounds % 50 == 0) env.Tick(); }
    stop = true; foreach (var t in threads) t.Join(); Host.P("threads: sum " + sum + (rounds > 1000 ? " enough rounds" : " few rounds " + rounds));
  }
}
