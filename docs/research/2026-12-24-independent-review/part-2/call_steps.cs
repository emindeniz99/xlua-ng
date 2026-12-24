using System; using System.Collections.Generic; using System.Text; using XLua;
[CSharpCallLua] public delegate int IntFn(int a, int b);
[CSharpCallLua] public delegate double DblFn(double a);
[CSharpCallLua] public delegate bool BoolFn(bool a, int b, double c);
[CSharpCallLua] public delegate string StrFn(string s);
[CSharpCallLua] public delegate long LongFn(long a);
[CSharpCallLua] public delegate uint UIntFn(uint a);
[CSharpCallLua] public delegate byte ByteFn(byte a);
[CSharpCallLua] public delegate void TblFn(LuaTable t, int a);
[CSharpCallLua] public interface ICalc { int Add(int a, int b); string Name { get; set; } double Half(double d); void Take(LuaTable t); bool Flag(bool b); }
[LuaCallCSharp] public class T {
  public int F; public int P { get; set; }
  public int Add(int a) { return F + a; }
  public static int SAdd(int a, int b) { return a + b; }
  public static double D3(double a, double b, double c) { return a + b + c; }
  public static bool B(bool a, int b, double c) { return a && b > 0 && c > 0; }
  public static long L(long a) { return a; }
  public static uint U(uint a) { return a; }
  public static byte By(byte a) { return a; }
  public static short Sh(short a, ushort b, sbyte c) { return (short)(a + b + c); }
  public static float Fl(float a, char c) { return a + c; }
  public static string S(string s) { return s == null ? "<null>" : s.Length + ":" + Hex(s); }
  public static string Echo(string s) { return s; }
  public static int Four(int a, int b, int c, int d) { return a + b + c + d; }
  public double Mix(int a, double b, bool c) { return F + a + b + (c ? 1 : 0); }
  public static string Hex(string s) { var sb = new StringBuilder(); foreach (char ch in s) sb.Append(((int)ch).ToString("x")).Append(' '); return sb.ToString().Trim(); }
}
public static class Fixture {
  static int n, bad;
  static void Eq(string name, object want, Func<object> f) {
    object got; try { got = f(); } catch (Exception e) { got = "EXC " + e.GetType().Name + ": " + e.Message.Split('\n')[0]; }
    n++; string g = Convert.ToString(got, System.Globalization.CultureInfo.InvariantCulture), w = Convert.ToString(want, System.Globalization.CultureInfo.InvariantCulture);
    if (g != w) { bad++; Console.WriteLine("DIFF " + name + ": got [" + g + "] want [" + w + "]"); } else if (Environment.GetEnvironmentVariable("ALL") != null) Console.WriteLine("ok " + name + " " + g);
  }
  static void Show(string name, Func<object> f) { object got; try { got = f(); } catch (Exception e) { got = "EXC " + e.GetType().Name + ": " + e.Message.Split('\n')[0]; } Console.WriteLine(name + " => " + Convert.ToString(got, System.Globalization.CultureInfo.InvariantCulture)); }
  public static void Run(LuaEnv env) {
    var L = (IntPtr)typeof(LuaEnv).GetProperty("L", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(env); int top0 = XLua.LuaDLL.Lua.lua_gettop(L);
    Func<string, object> lua = code => { var r = env.DoString(code); return r == null ? "<none>" : r.Length == 1 ? r[0] : string.Join("|", Array.ConvertAll(r, x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture))); };
    // ---- strings into Lua
    var strings = new List<string> { "", "a", "\0", "a\0b", "\0\0", new string('x', 255), new string('x', 256), new string('x', 257), new string('x', 5000),
      "é", new string('é', 127), new string('é', 128), new string('é', 129), new string('x', 255) + "é", new string('x', 254) + "é", "\ud83d\ude00", "\ud83d", "a\udc00b", "\ud83d" + new string('x', 255), "日本語", "x\u0080", "\uffff" };
    int si = 0;
    foreach (var s in strings) {
      si++;
      byte[] utf8 = Encoding.UTF8.GetBytes(s); string round = Encoding.UTF8.GetString(utf8);
      env.Global.Set("s", s);
      Eq("set/len #" + si, (long)utf8.Length, () => lua("return #s"));
      Eq("set/get #" + si, round, () => env.Global.Get<string>("s"));
      Eq("arg #" + si, (long)utf8.Length, () => lua("return #CS.T.Echo(s)"));
      // as a key
      var t = env.NewTable(); t.Set(s, 7); Eq("key get #" + si, 7, () => t.Get<string, int>(s)); Eq("key contains #" + si, true, () => t.ContainsKey(s));
      env.Global.Set("t", t); Eq("key in lua #" + si, (long)utf8.Length, () => lua("local k = next(t) return #k"));
      Eq("key raw bytes #" + si, BitConverter.ToString(utf8), () => { var b = env.Global.Get<byte[]>("s"); return BitConverter.ToString(b); });
      t.Dispose();
    }
    Eq("null string set", "nil", () => { env.Global.Set<string, string>("s", null); return lua("return type(s)"); });
    Eq("null arg from lua", "<null>", () => lua("return CS.T.S(nil)"));
    Eq("empty arg from lua", "0:", () => lua("return CS.T.S('')"));
    Eq("zeros from lua", "3:61 0 62", () => lua("return CS.T.S('a\\0b')"));
    Eq("invalid utf8 from lua", "3:61 fffd 62", () => lua("return CS.T.S('a\\xffb')"));
    Eq("truncated utf8 from lua", "2:61 fffd", () => lua("return CS.T.S('a\\xe6\\x97')"));
    Eq("long invalid from lua", 600, () => ((string)lua("return CS.T.Echo(string.rep('\\xff', 600))")).Length);
    Eq("path get", 5L, () => { lua("p = {q = {r = 5}}"); return env.Global.GetInPath<long>("p.q.r"); });
    Eq("path empty", null, () => env.Global.GetInPath<object>(""));
    Show("path nul", () => env.Global.GetInPath<object>("p\0.q"));
    Show("path long", () => env.Global.GetInPath<object>(new string('p', 300) + ".q"));
    Show("path non-ascii", () => { lua("_G['é'] = {x = 3}"); return env.Global.GetInPath<object>("é.x"); });
    // ---- values into C# (xlua_to_values)
    string[] calls = {
      "return CS.T.SAdd(1, 2)", "return pcall(CS.T.SAdd, 1)", "return pcall(CS.T.SAdd, 'a', 2)", "return pcall(CS.T.SAdd, '5', 2)", "return pcall(CS.T.SAdd, 1.5, 2)", "return pcall(CS.T.SAdd, 2^40, 2)",
      "return pcall(CS.T.SAdd, nil, 2)", "return pcall(CS.T.SAdd, true, 2)", "return pcall(CS.T.SAdd, 1, 2, 3)", "return pcall(CS.T.SAdd, -2^31, 0)", "return pcall(CS.T.SAdd, 2^31, 0)", "return pcall(CS.T.SAdd, 0/0, 0)", "return pcall(CS.T.SAdd, 1/0, 0)",
      "return CS.T.D3(1, 2.5, '3')", "return pcall(CS.T.D3, 1, 2)", "return pcall(CS.T.D3, {}, 2, 3)", "return CS.T.B(true, 1, 1)", "return pcall(CS.T.B, nil, 1, 1)", "return pcall(CS.T.B, 1, 1, 1)", "return pcall(CS.T.B, 'x', 1, 1)",
      "return CS.T.L(2^53)", "return pcall(CS.T.L, 2^63)", "return pcall(CS.T.L, math.mininteger)", "return pcall(CS.T.L, 1.5)", "return pcall(CS.T.U, -1)", "return pcall(CS.T.U, 2^32)", "return pcall(CS.T.U, 4294967295)", "return pcall(CS.T.By, 256)", "return pcall(CS.T.By, -1)",
      "return pcall(CS.T.Sh, 40000, 70000, 200)", "return pcall(CS.T.Fl, 1.5, 65)", "return pcall(CS.T.Fl, 1.5, 'A')", "return pcall(CS.T.Fl, 1e300, 65)", "return CS.T.Four(1, 2, 3, 4)", "return pcall(CS.T.Four, 1, 2, 3)", "return pcall(CS.T.Four, 1, 2, 3, 'x')",
      "local o = CS.T() o.F = 10 return o:Add(5), o:Mix(1, 2.5, true)", "local o = CS.T() return pcall(o.Add, nil, 5)", "local o = CS.T() return pcall(o.Add, 5, 5)", "local o = CS.T() return pcall(o.Add, {}, 5)", "local o = CS.T() return pcall(o.Add, CS.System.Object(), 5)",
      "local o = CS.T() return pcall(o.Add, o)", "local o = CS.T() return pcall(o.Add, o, 'x')", "local o = CS.T() return pcall(o.Mix, o, 1, 2)", "local o = CS.T() return pcall(o.Mix, o, 1, 2, nil)", "local o = CS.T() return pcall(o.Mix, o, 1.5, 2, true)",
      "local o = CS.T() o.P = 3 o.F = 4 return o.P + o.F", "local o = CS.T() return pcall(function() o.P = 'x' end)", "local o = CS.T() return pcall(function() o.F = 1.5 end)", "local o = CS.T() return pcall(function() o.P = 2^40 end)",
      "return pcall(CS.T.SAdd, setmetatable({}, {__index = function() error('idx') end}), 1)",
    };
    foreach (var c in calls) Show(c, () => lua(c));
    Eq("stack after calls", top0, () => XLua.LuaDLL.Lua.lua_gettop(L));
    // ---- C# into Lua (xlua_call_values, xlua_pcall_value, xlua_method_prepare)
    Show("IntFn", () => env.Global.Get<IntFn>("math") == null ? 0 : 0);
    lua("function add(a, b) return a + b end function half(d) return d / 2 end function flag(a, b, c) return a and b > 0 and c > 0 end function str(s) return s end function boom() error('boom') end function none() end function many() return 1, 2, 3 end function f15() return 1.5 end function fs() return 'x' end function big() return 2^40 end function tbl(t, a) t.v = a end");
    Show("add", () => env.Global.Get<IntFn>("add")(2, 3));
    Show("add -> boom", () => env.Global.Get<IntFn>("boom")(2, 3));
    Show("add -> none", () => env.Global.Get<IntFn>("none")(2, 3));
    Show("add -> many", () => env.Global.Get<IntFn>("many")(2, 3));
    Show("add -> 1.5", () => env.Global.Get<IntFn>("f15")(2, 3));
    Show("add -> string", () => env.Global.Get<IntFn>("fs")(2, 3));
    Show("add -> 2^40", () => env.Global.Get<IntFn>("big")(2, 3));
    Show("dbl", () => env.Global.Get<DblFn>("half")(5));
    Show("dbl -> none", () => env.Global.Get<DblFn>("none")(5));
    Show("dbl -> string", () => env.Global.Get<DblFn>("fs")(5));
    Show("bool", () => env.Global.Get<BoolFn>("flag")(true, 1, 1));
    Show("bool -> none", () => env.Global.Get<BoolFn>("none")(true, 1, 1));
    Show("bool -> 1", () => env.Global.Get<BoolFn>("many")(true, 1, 1));
    Show("long max", () => env.Global.Get<LongFn>("str")(long.MaxValue));
    Show("long min", () => env.Global.Get<LongFn>("str")(long.MinValue));
    Show("uint max", () => env.Global.Get<UIntFn>("str")(uint.MaxValue));
    Show("uint -> 2^40", () => env.Global.Get<UIntFn>("big")(1));
    Show("byte -> 2^40", () => env.Global.Get<ByteFn>("big")(1));
    Show("byte 255", () => env.Global.Get<ByteFn>("str")(255));
    Show("str null", () => env.Global.Get<StrFn>("str")(null) == null);
    Show("str empty", () => env.Global.Get<StrFn>("str")("").Length);
    var dead = env.NewTable(); dead.Dispose();
    Show("disposed table arg", () => { env.Global.Get<TblFn>("tbl")(dead, 1); return "no error"; });
    Eq("stack after delegates", top0, () => XLua.LuaDLL.Lua.lua_gettop(L));
    lua("calc = {Add = function(self, a, b) return a + b end, Name = 'n', Half = function(self, d) return d / 2 end, Take = function(self, t) end, Flag = function(self, b) return not b end}");
    var calc = env.Global.Get<ICalc>("calc");
    Show("iface Add", () => calc.Add(1, 2)); Show("iface Name", () => calc.Name); Show("iface Half", () => calc.Half(3)); Show("iface Flag", () => calc.Flag(false));
    Show("iface disposed arg", () => { calc.Take(dead); return "no error"; });
    lua("calc.Add = nil"); Show("iface missing method", () => calc.Add(1, 2));
    lua("calc.Add = 5"); Show("iface method is a number", () => calc.Add(1, 2));
    lua("calc.Add = setmetatable({}, {__call = function(self, me, a, b) return a * b end})"); Show("iface callable table", () => calc.Add(3, 4));
    lua("calc.Add = function() error({code = 1}) end"); Show("iface error object", () => calc.Add(1, 2));
    lua("setmetatable(calc, {__index = function(t, k) error('index ' .. k) end}) calc.Half = nil"); Show("iface __index raises", () => calc.Half(1));
    lua("setmetatable(calc, {__index = function(t, k) return function(self, d) return d * 10 end end})"); Show("iface __index gives", () => calc.Half(1));
    Eq("stack after interface", top0, () => XLua.LuaDLL.Lua.lua_gettop(L));
    // ---- in a coroutine, and with a gc step between
    Show("coroutine", () => lua("local co = coroutine.wrap(function() local o = CS.T() o.F = 1 coroutine.yield(o:Add(1)) return CS.T.SAdd(3, 4) end) return co(), co()"));
    Show("gc while calling", () => lua("local o = CS.T() local s = 0 for i = 1, 20000 do setmetatable({}, {__gc = function() s = s + CS.T.SAdd(1, 0) end}) s = s + o:Add(i) + #CS.T.Echo('k' .. i) if i % 1000 == 0 then collectgarbage() end end return s > 0"));
    Eq("stack at end", top0, () => XLua.LuaDLL.Lua.lua_gettop(L));
    Console.WriteLine("checks " + n + ", diffs " + bad);
  }
}
