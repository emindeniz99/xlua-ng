using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Reflection; using System.Text; using XLua;
public static class Fz {
  public static StringBuilder Log = new StringBuilder();
  static readonly Dictionary<Type, object> mk = new Dictionary<Type, object>();
  public static void Set<T>(T v) { mk[typeof(T)] = v; }
  public static T Mk<T>() { object o; if (mk.TryGetValue(typeof(T), out o)) return (T)o; return default(T); }
  public static void L(string id, params object[] a) { Log.Append(id).Append('(').Append(string.Join(", ", a.Select(x => Show(x)).ToArray())).Append(");"); }
  public static string Take() { var s = Log.ToString(); Log.Length = 0; return s; }
  public static string TypeName(Type t) { return t.ToString(); }
  public static string Show(object o) { return Show(o, 0); }
  static string Show(object o, int d) {
    if (o == null) return "null"; var t = o.GetType(); var inv = CultureInfo.InvariantCulture;
    if (o is string) return "\"" + o + "\""; if (o is char) return "char " + (int)(char)o; if (o is bool) return o.ToString();
    if (o is double) return "double " + ((double)o).ToString("R", inv); if (o is float) return "float " + ((float)o).ToString("R", inv);
    if (t.IsPrimitive || o is decimal) return t.Name + " " + (o is IFormattable ? ((IFormattable)o).ToString(null, inv) : o.ToString());
    if (t.IsEnum) return t + "." + o + "=" + Convert.ToString(Convert.ChangeType(o, Enum.GetUnderlyingType(t)), inv);
    if (o is Type) return "Type " + o; if (o is DateTime) return "DT " + ((DateTime)o).Ticks; if (o is Delegate) return "delegate " + t;
    if (o is LuaTable) return "LuaTable"; if (o is LuaFunction) return "LuaFunction"; if (o is LuaBase) return "bridge";
    if (d > 3) return t.ToString();
    if (o is Array) { var a = (Array)o; return t + "{" + string.Join(",", a.Cast<object>().Take(20).Select(x => Show(x, d + 1)).ToArray()) + "}"; }
    if (o is IDictionary) { var l = new List<string>(); foreach (DictionaryEntry e in (IDictionary)o) l.Add(Show(e.Key, d + 1) + ":" + Show(e.Value, d + 1)); l.Sort(StringComparer.Ordinal); return t + "{" + string.Join(",", l.ToArray()) + "}"; }
    if (o is IEnumerable) return t + "{" + string.Join(",", ((IEnumerable)o).Cast<object>().Take(20).Select(x => Show(x, d + 1)).ToArray()) + "}";
    return t + "{" + string.Join(",", t.GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => f.Name + "=" + Show(f.GetValue(o), d + 1)).ToArray()) + "}";
  }
  public static object Obj(object o) { return o; } public static object[] Arr(params object[] a) { return a; }
  static void Run<A>(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, A>> s, A a) { s.Target(s, a); }
  static void Run<A, B>(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, A, B>> s, A a, B b) { s.Target(s, a, b); }
  static void Run<A, B, C>(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, A, B, C>> s, A a, B b, C c) { s.Target(s, a, b, c); }
  static void Run<A, B, C, D>(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, A, B, C, D>> s, A a, B b, C c, D d) { s.Target(s, a, b, c, d); }
  // The method C#'s own binder picks for these arguments ("" when it refuses them).
  public static string Dyn(object o, string name, object[] args, int n) {
    if (args == null) args = new object[0]; if (args.Length < n) Array.Resize(ref args, n);
    for (int i = 0; i < n; i++) { if (args[i] is LuaBase) return ""; if (args[i] is long && (long)args[i] == (int)(long)args[i]) args[i] = (int)(long)args[i]; }
    bool st = o is Type; var infos = new List<Microsoft.CSharp.RuntimeBinder.CSharpArgumentInfo>();
    infos.Add(Microsoft.CSharp.RuntimeBinder.CSharpArgumentInfo.Create(st ? Microsoft.CSharp.RuntimeBinder.CSharpArgumentInfoFlags.IsStaticType | Microsoft.CSharp.RuntimeBinder.CSharpArgumentInfoFlags.UseCompileTimeType : 0, null));
    for (int i = 0; i < n; i++) infos.Add(Microsoft.CSharp.RuntimeBinder.CSharpArgumentInfo.Create(0, null));
    var b = Microsoft.CSharp.RuntimeBinder.Binder.InvokeMember(Microsoft.CSharp.RuntimeBinder.CSharpBinderFlags.ResultDiscarded, name, null, typeof(Fz), infos);
    Take();
    try {
      switch (n) {
        case 0: if (st) Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, Type>>.Create(b), (Type)o); else Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, object>>.Create(b), o); break;
        case 1: if (st) Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, Type, object>>.Create(b), (Type)o, args[0]); else Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, object, object>>.Create(b), o, args[0]); break;
        case 2: if (st) Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, Type, object, object>>.Create(b), (Type)o, args[0], args[1]); else Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, object, object, object>>.Create(b), o, args[0], args[1]); break;
        case 3: if (st) Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, Type, object, object, object>>.Create(b), (Type)o, args[0], args[1], args[2]); else Run(System.Runtime.CompilerServices.CallSite<Action<System.Runtime.CompilerServices.CallSite, object, object, object, object>>.Create(b), o, args[0], args[1], args[2]); break;
        default: return ""; }
    } catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException e) { Take(); return e.Message.IndexOf("ambig") >= 0 ? "ambiguous" : ""; } catch (Exception e) { return "EX " + e.GetType().Name; }
    return Take(); }
  static int Main(string[] a) {
    Console.OutputEncoding = new UTF8Encoding(false);
    CultureInfo.DefaultThreadCurrentCulture = System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
    var setup = typeof(Fz).Assembly.GetType("Setup"); if (setup != null) setup.GetMethod("Run").Invoke(null, null);
    var env = new LuaEnv();
    env.DoString(File.ReadAllText(a[0]), "prelude");
    for (int i = 1; i < a.Length; i++) env.DoString(File.ReadAllText(a[i]), "@t");
    env.DoString("io.stdout:flush()");
    var L = (IntPtr)typeof(LuaEnv).GetField("rawL", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(env); Console.WriteLine("top\t" + XLua.LuaDLL.Lua.lua_gettop(L));
    return 0; }
}
