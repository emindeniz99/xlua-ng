// Random sequences of LuaScript operations inside each other, like Life.cs for LuaEnv: 48
// operations, from C# or from host functions that the contexts of a script call. After each
// round the script must still answer, and only documented exceptions may leave an operation.
//   LuaScriptLife.dll FROM TO [options]   options, in one word: limits, intr
//   (another thread calls Interrupt), trace
using System; using System.Collections.Generic; using System.Threading; using XLua;
public static class LuaScriptLife {
  static Random rnd; static volatile LuaScript s; static int budget, depth; static bool trace; static bool lim; static int libs;
  static List<LuaTableRef> tabs; static List<LuaFunctionRef> funs; static List<LuaCoroutine> cos; static List<LuaValue> vals; static List<LuaBufferRef> bufs;
  static Dictionary<string,int> stats = new Dictionary<string,int>();
  static void T(string m) { if (trace) { Console.WriteLine(new string(' ', Math.Max(0, depth)) + m); Console.Out.Flush(); } }
  const string Code = @"
local op, log = op, {}
local ctx = {}
local function def(f) ctx[#ctx + 1] = f end
def(function() return op() end)
def(function() return pcall(op) end)
def(function() return op(), op() end)
def(function() local co = coroutine.create(function() op() coroutine.yield(op()) return op() end) coroutine.resume(co) op(co) return coroutine.resume(co) end)
def(function() return coroutine.wrap(function() return op() end)() end)
def(function() local co = coroutine.create(function() local x <close> = setmetatable({}, {__close = function() op() end}) coroutine.yield() end) coroutine.resume(co) op() return coroutine.close(co) end)
def(function() local x <close> = setmetatable({}, {__close = function(_, e) op() end}) return op() end)
def(function() local x <close> = setmetatable({}, {__close = function(_, e) op() error('close') end}) error('body') end)
def(function() local x <close> = setmetatable({}, {__close = function(_, e) op() end}) return coroutine.yield(1) end)
def(function() return setmetatable({}, {__index = function(t, k) return op() end}).x end)
def(function() setmetatable({}, {__newindex = function(t, k, v) op() end}).x = 1 end)
def(function() return #setmetatable({}, {__len = function(t) op() return 2 end}) end)
def(function() return setmetatable({}, {__add = function(t) return op() end}) + 1 end)
def(function() return setmetatable({}, {__concat = function(t) return op() end}) .. 'x' end)
def(function() return setmetatable({}, {__eq = function(t) return op() end}) == setmetatable({}, {}) end)
def(function() return tostring(setmetatable({}, {__tostring = function(t) op() return 'x' end})) end)
def(function() for k in pairs(setmetatable({}, {__pairs = function(t) op() return next, {1, 2} end})) do op() end end)
def(function() return ('abc'):gsub('.', function(c) op() end) end)
def(function() local t = {3, 1, 2} table.sort(t, function(a, b) op() return a < b end) return t end)
def(function() return xpcall(function() op() error('x') end, function(m) op() return m end) end)
def(function() return xpcall(function() op() error('x') end, function(m) op() error('y') end) end)
def(function() error(setmetatable({}, {__tostring = function() op() return 'err' end})) end)
def(function() local p, n = {'return ', 'op()'}, 0 local f, e = load(function() n = n + 1 op() return p[n] end) if f then return f() end return e end)
def(function() error({code = op()}) end)
def(function() coroutine.yield(op()) op() coroutine.yield(1, {}, function() end) return op() end)
def(function() return coroutine.wrap(function() return pcall(function() op() coroutine.yield(1) op() end) end)() end)
def(function() local ok, r = pcall(setmetatable, {}, {__gc = function() op() end}) for i = 1, 300 do local t = {i} end return ok end)
def(function() return hy(1, {}, function() return op() end) end)
def(function() return pcall(hy, 1) end)
def(function() return hf(hf) end)
def(function() return hf(function() return op() end, {1}, coroutine.create(op), 'str', 1.5, true) end)
def(function() return hret() end)
def(function() return select('#', hmany(math and 20 or 3)) end)
def(function() return herr(op()) end)
def(function() return pcall(herr, 1) end)
def(function() local co co = coroutine.wrap(function() return co() end) return co() end)
def(function() local function r() return op(r()) end return r() end)
def(function() local function r() op() return (r()) end return r() end)
def(function() local t = {} for i = 1, 2000 do t[i] = {i, tostring(i)} end op() return t end)
def(function() return ('x'):rep(100000) .. tostring(op()) end)
def(function() while true do op() end end)
def(function() while true do pcall(op) end end)
def(function() local co = coroutine.running() op(co) if coroutine.isyieldable() then coroutine.yield(co) end return co end)
def(function() if coroutine.close and _VERSION == 'Lua 5.5' then return coroutine.close(coroutine.running()) end end)
def(function() g = {op(), x = {y = {}}, f = op} return g, g.x, op end)
def(function() return buffer and buffer.create(16), buffer and buffer.fromstring and buffer.fromstring('abc') end)
def(function() return hcall(function(...) op() return ... end, 1, 'a', {}) end)
def(function() local co = coroutine.create(function() hcall(function() coroutine.yield(1) end) end) return coroutine.resume(co) end)
def(function() local co = coroutine.create(function() hy(op()) return op() end) coroutine.resume(co) op(co) return coroutine.resume(co, op()) end)
def(function() return table.concat({1, 2, 3}, ','), table.unpack({op(), op()}) end)
def(function() local g <const> = 1 return (function(...) return ... end)(op(), op(), op()) end)
nctx = #ctx
function run(i, ...) return ctx[i](...) end
function id(x) return x end
";
  static LuaValue Pick() {
    switch (rnd.Next(14)) {
      case 0: return LuaValue.Nil; case 1: return true; case 2: return rnd.Next(-5, 100); case 3: return 1.5; case 4: return "str"; case 5: return LuaValue.FromBytes(new byte[] { 0, 255, 65 });
      case 6: case 7: if (tabs.Count > 0) return tabs[rnd.Next(tabs.Count)]; break;
      case 8: case 9: if (funs.Count > 0) return funs[rnd.Next(funs.Count)]; break;
      case 10: if (cos.Count > 0) return cos[rnd.Next(cos.Count)]; break;
      case 11: if (vals.Count > 0) return vals[rnd.Next(vals.Count)]; break;
      case 12: if (bufs.Count > 0) return bufs[rnd.Next(bufs.Count)]; break;
    } return "k" + rnd.Next(4);
  }
  static void Keep(LuaValue v) { if (rnd.Next(3) == 0) v.Dispose(); else if (vals.Count < 40) vals.Add(v); else v.Dispose(); }
  static LuaTableRef Tab() { return tabs.Count == 0 || rnd.Next(5) == 0 ? s.Globals : tabs[rnd.Next(tabs.Count)]; }
  static LuaFunctionRef Fun() { return funs.Count == 0 ? s.Globals.GetFunction("id") : funs[rnd.Next(funs.Count)]; }
  static LuaCoroutine Co() { return cos.Count == 0 ? s.Start("run", rnd.Next(1, nctx + 1)) : cos[rnd.Next(cos.Count)]; }
  static int nctx;
  static void TrimAll() { while (tabs.Count > 20) { tabs[0].Dispose(); tabs.RemoveAt(0); } while (funs.Count > 20) { funs[0].Dispose(); funs.RemoveAt(0); } while (cos.Count > 10) { try { cos[0].Dispose(); } catch (InvalidOperationException) { } cos.RemoveAt(0); } }
  static void One(int k) {
    Span<LuaValue> two = new LuaValue[2];
    switch (k) {
      case 0: case 1: case 2: { int c = rnd.Next(1, nctx + 1); T("run " + c); int n = s.Call("run", new LuaValue[] { c, Pick() }, two); for (int i = 0; i < Math.Min(n, 2); i++) Keep(two[i]); break; }
      case 3: case 4: { int c = rnd.Next(1, nctx + 1); T("start " + c); var co = s.Start("run", c, Pick()); cos.Add(co); break; }
      case 5: case 6: case 7: { var co = Co(); T("resume " + co.Status); if (rnd.Next(3) == 0) co.Resume(Pick(), Pick()); else co.Resume(); for (int i = 0; i < co.ValueCount; i++) Keep(co[i]); break; }
      case 8: { var co = Co(); T("close " + co.Status); co.Close(); break; }
      case 9: { var co = Co(); T("codispose " + co.Status); co.Dispose(); break; }
      case 10: { var co = Co(); T("retain"); cos.Add(co.Retain()); break; }
      case 11: tabs.Add(s.NewTable(rnd.Next(4), rnd.Next(4))); break;
      case 12: Tab().Set(Pick(), Pick()); break;
      case 13: Tab().Set("k" + rnd.Next(4), Pick()); break;
      case 14: Keep(Tab().Get(Pick())); break;
      case 15: { var t = Tab(); T("len " + t.Length); break; }
      case 16: { T("pairs"); int n = 0; foreach (var p in Tab().Pairs()) { if (rnd.Next(3) == 0) Keep(p.Key); if (rnd.Next(3) == 0) Keep(p.Value); if (rnd.Next(4) == 0) Op(); if (rnd.Next(30) == 0) throw new ApplicationException("in pairs"); if (++n > 30) break; } break; }
      case 17: { T("ipairs"); int n = 0; foreach (var p in Tab().IPairs()) { Op(); if (++n > 5) break; } break; }
      case 18: { if (tabs.Count > 0) { T("tdispose"); tabs[rnd.Next(tabs.Count)].Dispose(); } break; }
      case 19: { if (funs.Count > 0) { funs[rnd.Next(funs.Count)].Dispose(); } break; }
      case 20: { var f = Fun(); T("fcall"); int n = f.Call(new LuaValue[] { rnd.Next(1, nctx + 1), Pick() }, two); for (int i = 0; i < Math.Min(n, 2); i++) Keep(two[i]); break; }
      case 21: funs.Add(s.Globals.GetFunction(rnd.Next(2) == 0 ? "run" : "id")); break;
      case 22: funs.Add(s.Compile("local a = ... return a, op()", "chunk", tabs.Count > 0 && rnd.Next(2) == 0 ? tabs[0] : default(LuaTableRef))); break;
      case 23: { T("load"); s.Load(rnd.Next(4) == 0 ? "syntax error" : "k1 = {} return op(), k1", "c" + rnd.Next(3), two); Keep(two[0]); Keep(two[1]); break; }
      case 24: T("gc"); s.CollectGarbage(); break;
      case 25: T("interrupt"); s.Interrupt(); break;
      case 26: T("dispose"); s.Dispose(); break;
      case 27: { T("memlimit"); if (lim) s.MemoryLimit = rnd.Next(3) == 0 ? 0 : s.MemoryUsed + rnd.Next(200000); break; }
      case 28: if (lim) s.InstructionLimit = rnd.Next(3) == 0 ? 0 : rnd.Next(1, 20000); break;
      case 29: if (lim) s.TimeLimit = TimeSpan.FromMilliseconds(rnd.Next(3) == 0 ? 2000 : rnd.Next(1, 20)); break;
      case 30: T("register"); s.Register("op", Host); break;
      case 31: T("unregister"); s.Unregister("k" + rnd.Next(4)); break;
      case 32: s.Register("k" + rnd.Next(4), Host); break;
      case 33: s.Register("lib.f" + rnd.Next(3), Host); break;
      case 34: tabs.Add(s.NewEnvironment()); break;
      case 35: { var t = Tab(); t.Call(rnd.Next(2) == 0 ? "op" : "k1"); break; }
      case 36: s.Register(Tab(), "h", Host); break;
      case 37: s.Unregister(Tab(), "h"); break;
      case 38: { T("dict"); Tab().ToDictionary(4); break; }
      case 39: if (bufs.Count < 8) bufs.Add(s.NewBuffer(rnd.Next(64))); break;
      case 40: if (bufs.Count > 0) { var b = bufs[rnd.Next(bufs.Count)]; if (b.IsValid && b.Length > 0) { b.WriteByte(0, 7); b.AsSpan()[0] = 3; b.ToArray(); } } break;
      case 41: if (bufs.Count > 0) { int i = rnd.Next(bufs.Count); bufs[i].Dispose(); if (rnd.Next(2) == 0) bufs.RemoveAt(i); } break;
      case 42: { T("throw"); throw new ApplicationException("host"); }
      case 43: Tab().SetNewTable("k" + rnd.Next(4)); break;
      case 44: { T("run co driver"); var co = Co(); var e = co.Run(Driver); for (int i = 0; i < 6 && e.MoveNext(); i++) if (rnd.Next(3) == 0) Op(); if (rnd.Next(2) == 0) ((IDisposable)e).Dispose(); break; }
      case 45: if (vals.Count > 0) { int i = rnd.Next(vals.Count); vals[i].ToString(); vals[i].GetHashCode(); vals[i].Dispose(); } break;
      case 46: { var x = s.Call<string>("id", "é" + rnd.Next()); break; }
      case 47: { T("async"); var co = Co(); var t = co.RunAsync(AsyncDriver); if (t.IsFaulted) { var ig = t.Exception; if (!Fine(ig.InnerException)) throw ig.InnerException; } break; }
    }
  }
  static async System.Threading.Tasks.ValueTask AsyncDriver(LuaCoroutine co, LuaReply r, CancellationToken ct) { Op(); r.Set(1); }
  static System.Collections.IEnumerator Driver(LuaCoroutine co, LuaReply r) { Op(); yield return null; r.Set(Pick()); if (rnd.Next(4) == 0) throw new ApplicationException("driver"); }
  static bool Fine(Exception e) { return e is LuaException || e is InvalidOperationException || e is ArgumentException || e is ApplicationException || e is NotSupportedException || e is OperationCanceledException || e is LuaTypeException; }
  static void Op() {
    if (budget <= 0 || depth > 7 || s.IsDisposed) return; budget--; depth++; int k = rnd.Next(48); if (k == 26 && rnd.Next(4) != 0) k = 0;
    try { T("op" + k); One(k); } catch (Exception e) { T("! " + e.GetType().Name + " " + e.Message.Split('\n')[0]); if (!Fine(e)) { Console.WriteLine("ODD " + e); throw new Exception("odd: " + e, e); } string key = e.GetType().Name; int c; stats.TryGetValue(key, out c); stats[key] = c + 1; if (rnd.Next(4) == 0) throw; }
    finally { depth--; if (!s.IsDisposed && depth == 0) TrimAll(); }
  }
  static void Host(ref LuaCall c) {
    Op(); if (s.IsDisposed) throw new Exception("disposed while running");
    if (c.ArgCount > 0) { int i = rnd.Next(c.ArgCount); switch (c.ArgType(i)) { case LuaType.Table: { var t = c.GetTable(i); Op(); t.Set("h", 1); if (rnd.Next(3) == 0 && tabs.Count < 40) tabs.Add(t.Retain()); break; }
      case LuaType.Function: { var f = c.GetFunction(i); if (rnd.Next(2) == 0 && depth < 5 && budget > 0) f.Call(1); Op(); if (f.IsValid && rnd.Next(3) == 0 && funs.Count < 40) funs.Add(f.Retain()); break; }
      case LuaType.Coroutine: { var co = c.GetCoroutine(i); Op(); if (rnd.Next(2) == 0) co.Resume(); if (rnd.Next(3) == 0) cos.Add(co.Retain()); break; }
      case LuaType.String: c.GetString(i); break; } }
    if (rnd.Next(3) == 0) c.Return(Pick()); if (rnd.Next(6) == 0) c.Return("text" + new string('x', rnd.Next(3000))); if (rnd.Next(8) == 0) for (int i = 0; i < 12; i++) c.Return(Pick());
  }
  static void HostYield(ref LuaCall c) { Op(); if (c.ArgCount > 0) c.Return(c.Get(0)); if (c.CanYield || rnd.Next(5) == 0) c.Yield(); }
  static void HostErr(ref LuaCall c) { Op(); if (rnd.Next(2) == 0) c.Return(1); throw new ApplicationException("herr é"); }
  static void HostCall(ref LuaCall c) { var f = c.GetFunction(0); var r = new LuaValue[3]; int n = f.Call(new LuaValue[] { c.ArgCount > 1 ? c.Get(1) : LuaValue.Nil }, r); Op(); for (int i = 0; i < Math.Min(3, n); i++) { c.Return(r[i]); r[i].Dispose(); } }
  static void HostMany(ref LuaCall c) { for (long i = 0; i < c.GetLong(0); i++) c.Return(i % 3 == 0 ? (LuaValue)"s" : i); Op(); }
  public static int Main(string[] a) {
    int from = int.Parse(a[0]), to = int.Parse(a[1]); lim = a.Length > 2 && a[2].Contains("limits"); trace = a.Length > 2 && a[2].Contains("trace");
    if (a.Length > 2 && a[2].Contains("intr")) new Thread(() => { var r = new Random(5); while (true) { var t = s; if (t != null) t.Interrupt(); if (r.Next(3) == 0) Thread.Sleep(r.Next(2)); else Thread.SpinWait(r.Next(3000)); } }) { IsBackground = true }.Start();
    for (int seed = from; seed < to; seed++) {
      if (trace) Console.WriteLine("SEED " + seed);
      rnd = new Random(seed); depth = 0; tabs = new List<LuaTableRef>(); funs = new List<LuaFunctionRef>(); cos = new List<LuaCoroutine>(); vals = new List<LuaValue>(); bufs = new List<LuaBufferRef>();
      var o = LuaOptions.ScriptDefaults; o.MemoryLimit = 32 << 20; o.Libraries = LuaLibs.Safe | LuaLibs.Buffer; o.InstructionLimit = 200000; o.TimeLimit = TimeSpan.FromSeconds(2); if (rnd.Next(3) == 0) o.HashSeed = 1;
      s = new LuaScript(o);
      s.Register("op", Host); s.Register("hf", Host); s.Register("hret", Host); s.Register("hy", HostYield); s.Register("herr", HostErr); s.Register("hcall", HostCall); s.Register("hmany", HostMany);
      for (int n = 0; ; n++) try { s.Load(Code, "life"); break; } catch (LuaInterruptedException) when (n < 1000) { }
      nctx = (int)s.Globals.GetLong("nctx");
      for (int i = 0; i < 25 && !s.IsDisposed; i++) {
        budget = 60; depth = 0; try { Op(); } catch (Exception e) { if (!Fine(e)) { Console.WriteLine("LIFE_FAIL seed " + seed + " " + e); return 3; } }
        if (s.IsDisposed) break;
        s.MemoryLimit = 0; s.InstructionLimit = 200000; s.TimeLimit = TimeSpan.FromSeconds(2);
        long r = 0; for (int tryn = 0; ; tryn++) try { r = s.Globals.GetFunction("id").Call<long>(41); break; } catch (LuaInterruptedException) when (tryn < 1000) { }
        if (r != 41) { Console.WriteLine("LIFE_FAIL seed " + seed + " id " + r); return 3; }
        for (int n = 0; n < 100; n++) { var t = s.NewTable(); t.Dispose(); }
      }
      if (!s.IsDisposed) {
        foreach (var x in tabs) x.Dispose(); foreach (var x in funs) x.Dispose(); foreach (var x in cos) x.Dispose(); foreach (var x in vals) x.Dispose(); foreach (var x in bufs) x.Dispose();
        s.CollectGarbage(); s.Dispose(); }
      try { s.Call("id"); Console.WriteLine("LIFE_FAIL seed " + seed + " call after dispose"); return 3; } catch (ObjectDisposedException) { }
    }
    foreach (var k in stats) Console.WriteLine(k.Value + "\t" + k.Key); Console.WriteLine("LS_OK"); return 0;
  }
}
