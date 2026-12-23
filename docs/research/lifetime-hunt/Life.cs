// Random sequences of LuaEnv operations inside each other: 52 operations, each run from C# or
// from one of the contexts of life.lua (__gc, __close, __index, __len, hooks, message handlers,
// coroutines, events, delegates, load readers, ...), on one or two environments. After every
// operation each environment's Lua stack must have its old size. run.sh builds and runs it;
// docs/research/2026-12-23-lifetime-hunt.md has the results.
//   Life.exe life.lua FROM TO [options]   options, in one word: limits, deep (almost no Lua
//   stack left), intr (another thread calls Interrupt), jit (the library is LuaJIT), trace
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using XLua;

[CSharpCallLua] public delegate int IntFn(int x);
[CSharpCallLua] public delegate object ObjFn(object x);
[CSharpCallLua] public delegate int RefFn(ref int x, out string s);
[CSharpCallLua] public interface IThing { int Add(int a); string Name { get; set; } }

public class Obj {
    public int v; public Obj next; public List<int> list = new List<int> { 1, 2, 3 };
    static readonly List<WeakReference> all = new List<WeakReference>();
    public Obj() { all.Add(new WeakReference(this)); }
    public event Action Ev; public static event Action SEv;
    public void Fire() { var e = Ev; if (e != null) e(); }
    public static void SFire() { var e = SEv; if (e != null) e(); }
    public static void SClear() { SEv = null; }
    // The events of every object still there: a subscribed Lua function keeps its env from being disposed.
    public static void ClearAll() { SClear(); foreach (var w in all) { var o = (Obj)w.Target; if (o != null) o.Ev = null; } all.Clear(); }
    public object this[int i] { get { return Life.Op(); } set { Life.Op(); } }
    public int Prop { get { Life.Op(); return v; } set { Life.Op(); v = value; } }
    public static int Sum(int[] a) { return a.Length; }
    public static int Count(List<int> a) { Life.Op(); return a.Count; }
    public static int Dict(Dictionary<string, int> a) { return a.Count; }
    public static object Echo(object o) { return o; }
    public static void Run(Action a) { a(); }
    public static int RunInt(IntFn a) { return a(3); }
    public static int RunRef(RefFn a) { int x = 1; string s; return a(ref x, out s); }
    public static int Thing(IThing t) { t.Name = "x"; return t.Add(1) + (t.Name == null ? 0 : 1); }
    public static void Params(string s, params object[] o) { Life.Op(); }
    public static void Two(LuaTable a, LuaFunction b) { }
    public override string ToString() { Life.Op(); return "obj"; }
    public static Obj operator +(Obj a, Obj b) { Life.Op(); return a; }
    public override bool Equals(object o) { return ReferenceEquals(this, o); }
    public override int GetHashCode() { return 7; }
}

public class Env {
    public LuaEnv e; public int id; public bool dead;
    public List<LuaTable> tables = new List<LuaTable>();
    public List<LuaFunction> funcs = new List<LuaFunction>();
    public List<Delegate> dels = new List<Delegate>(); public List<Delegate> dropped = new List<Delegate>(); // disposed only at the end
    public List<IThing> things = new List<IThing>();
}

public static class Life
{
    static Random rnd; static List<Env> envs = new List<Env>(); static List<Env> old = new List<Env>();
    static int budget, depth, maxDepth; static int count; static bool trace; static bool limits; static bool jit; static int seed;
    static bool noDispose;
    static Dictionary<string, int> seen = new Dictionary<string, int>();
    static StringBuilder log = new StringBuilder();
    static string lua;

    static void T(string s) { if (trace) { Console.WriteLine(new string(' ', depth) + s); Console.Out.Flush(); } }

    static Env NewEnv()
    {
        var x = new Env();
        LuaOptions o = null;
        if (limits || intr || rnd.Next(3) == 0) { o = new LuaOptions(); if (!jit) try { o.AllowInterrupt = intr || rnd.Next(2) == 0; } catch (Exception) { } }
        x.e = o == null ? new LuaEnv() : new LuaEnv(o);
        x.id = ++count;
        x.e.AddLoader((ref string p) => { if (p.StartsWith("m")) { Op(); return Encoding.UTF8.GetBytes("local o = ... CS.Life.Op() return {n = o}"); } return null; });
        targets = new LuaEnv[0]; if (args3.Contains("deep")) x.e.DoString("deepstack = true"); x.e.DoString(lua, "life");
        var ctx = x.e.Global.Get<LuaTable>("ctx");
        x.tables.Add(ctx);
        x.tables.Add(x.e.Global);
        for (int i = 1; i <= NC(x); i++) { var f = ctx.Get<int, LuaFunction>(i); x.funcs.Add(f); }
        envs.Add(x); if (intr) { var l = new List<LuaEnv>(); foreach (var q in envs) l.Add(q.e); foreach (var q in old) l.Add(q.e); targets = l.ToArray(); }
        return x;
    }
    static bool intr; static string args3 = "";
    static volatile LuaEnv[] targets = new LuaEnv[0]; static volatile bool intrStop;
    static void Interrupter() { var r = new Random(5); while (!intrStop) { var t = targets; if (t.Length > 0) t[r.Next(t.Length)].Interrupt(); if (r.Next(3) == 0) Thread.Sleep(r.Next(2)); else Thread.SpinWait(r.Next(3000)); } }
    static int nc; static int NC(Env x) { return nc = x.e.Global.Get<int>("nctx"); }

    static T1 Pick<T1>(List<T1> l) { return l[rnd.Next(l.Count)]; }
    static Env AnyEnv() { if (rnd.Next(25) == 0 && old.Count > 0) return Pick(old); return Pick(envs); }

    static object Val(Env x)
    {
        switch (rnd.Next(14)) {
            case 0: return rnd.Next(10); case 1: return "s" + rnd.Next(5); case 2: return null; case 3: return Pick(x.tables);
            case 4: return Pick(x.funcs); case 5: return new Obj(); case 6: return 1.5; case 7: return true;
            case 8: return x.dels.Count > 0 ? (object)Pick(x.dels) : 1; case 9: return Pick(AnyEnv().tables);
            case 10: return Pick(AnyEnv().funcs); case 11: return new int[] { 1, 2 }; case 12: return new List<int> { 1 };
            default: return new Exception("boxed");
        }
    }

    public static object Op()
    {
        if (budget <= 0 || depth > maxDepth) return null;
        budget--; depth++;
        try {
            var tops = new List<KeyValuePair<Env, int>>();
            foreach (var x in envs) tops.Add(new KeyValuePair<Env, int>(x, x.e.rawL == IntPtr.Zero ? -1 : XLua.LuaDLL.Bridge.lua_gettop(x.e.rawL)));
            Exception thrown = null; object r = null; string name = "";
            try { r = One(out name); }
            catch (Exception e) { thrown = lastEx = e; Note(name, e); T("! " + e.GetType().Name + " " + First(e.Message)); }
            foreach (var kv in tops) if (kv.Key.e.rawL != IntPtr.Zero && kv.Value >= 0) {
                int t = XLua.LuaDLL.Bridge.lua_gettop(kv.Key.e.rawL);
                if (t != kv.Value) { Fail("STACK " + kv.Value + " -> " + t + " after " + name + (thrown == null ? "" : " " + thrown.GetType().Name + " " + First(thrown.Message))); }
            }
            if (thrown != null && rnd.Next(2) == 0 && depth > 1) throw thrown;
            return r;
        } finally { depth--; }
    }
    static string First(string s) { if (s == null) return "null"; int i = s.IndexOf('\n'); if (i >= 0) s = s.Substring(0, i); return s.Length > 400 ? s.Substring(0, 400) : s; }
    static Exception lastEx; static void Fail(string s) { Console.WriteLine(lastEx); Console.WriteLine("LIFE_FAIL seed " + seed + ": " + s); Console.Out.Flush(); Environment.Exit(3); }
    static void Note(string name, Exception e)
    {
        string m = e.GetType().Name + ": " + First(e.Message);
        m = System.Text.RegularExpressions.Regex.Replace(m, "[0-9]+", "#");
        m = System.Text.RegularExpressions.Regex.Replace(m, "(c# exception( in \\w+)?: ?|XLua\\.\\w+: |\\[string \"[^\"]*\"\\]:#: )", "");
        int n; seen.TryGetValue(m, out n); seen[m] = n + 1;
        if (n == 0 && (e is NullReferenceException || e is System.Reflection.TargetInvocationException || e is IndexOutOfRangeException || e is KeyNotFoundException || e is ArgumentException && !(e is ArgumentOutOfRangeException)))
            log.AppendLine("ODD seed " + seed + " in " + name + ": " + e);
    }

    static object One(out string name)
    {
        var x = AnyEnv(); var e = x.e;
        int k = rnd.Next(52);
        name = "op" + k + " env" + x.id;
        T(name);
        switch (k) {
            case 0: case 1: case 2: case 3: case 4: case 5: case 6: case 7: {
                int i = rnd.Next(x.funcs.Count); name += " call " + i; T(" call " + i); return x.funcs[i].Call(Val(x), Val(x)); }
            case 8: case 9: case 10: { int c = 1 + rnd.Next(nc); T(" dostring ctx " + c); name += " ctx " + c; return e.DoString("return ctx[" + c + "](...)"); }
            case 11: { var f = x.e.LoadString<Action>("ctx[" + (1 + rnd.Next(nc)) + "]()"); (rnd.Next(2) == 0 ? x.dels : x.dropped).Add(f); f(); return f; }
            case 12: { var f = Pick(x.funcs).Cast<IntFn>(); x.dels.Add(f); return f(1); }
            case 13: { var f = Pick(x.funcs).Cast<ObjFn>(); x.dels.Add(f); return f(Val(x)); }
            case 14: { var f = Pick(x.funcs).Cast<RefFn>(); int q = 1; string s; return f(ref q, out s); }
            case 15: if (x.dels.Count > 0) { var d = Pick(x.dels); if (d is Action) ((Action)d)(); else if (d is IntFn) return ((IntFn)d)(2); else if (d is ObjFn) return ((ObjFn)d)(Val(x)); } return null;
            case 16: if (x.dels.Count > 0) { var d = Pick(x.dels); x.dels.Remove(d); var b = d.Target as IDisposable; if (b != null) b.Dispose(); return rnd.Next(2) == 0 ? d : null; } return null;
            case 17: e.Tick(); return null;
            case 18: e.FullGc(); return null;
            case 19: e.GcStep(rnd.Next(5)); return null;
            case 20: { var t = e.NewTable(); x.tables.Add(t); return t; }
            case 21: { var t = Pick(x.tables); return t.Get<object, object>(Val(x) ?? 1); }
            case 22: { var t = Pick(x.tables); t.Set<object, object>(rnd.Next(5), Val(x)); return t; }
            case 23: { var t = Pick(x.tables); t.Set<string, object>("k" + rnd.Next(5), Val(x)); return t; }
            case 24: { var t = Pick(x.tables); return t.GetInPath<object>(rnd.Next(2) == 0 ? "k1.k2" : "mt.a"); }
            case 25: { var t = Pick(x.tables); t.SetInPath<object>(rnd.Next(2) == 0 ? "k1.k2" : "mt.b", Val(x)); return t; }
            case 26: { var t = Pick(x.tables); t.ForEach<object, object>((a, b) => { Op(); }); return null; }
            case 27: return Pick(x.tables).Length;
            case 28: { var a = Pick(x.tables); return a.Equals(Pick(AnyEnv().tables)) ? 1 : a.GetHashCode(); }
            case 29: { int i = rnd.Next(x.tables.Count); if (i < 2) return null; var t = x.tables[i]; if (rnd.Next(4) != 0) x.tables.RemoveAt(i); t.Dispose(); return rnd.Next(2) == 0 ? t : null; }
            case 30: { int i = rnd.Next(x.funcs.Count); if (i < nc) return null; var t = x.funcs[i]; x.funcs.RemoveAt(i); t.Dispose(); return rnd.Next(2) == 0 ? t : null; }
            case 31: { var o = e.DoString("return mt, function(...) return ctx[" + (1 + rnd.Next(nc)) + "](...) end, coroutine.create(function() CS.Life.Op() coroutine.yield(1) CS.Life.Op() end)"); if (o[0] is LuaTable) x.tables.Add((LuaTable)o[0]); x.funcs.Add((LuaFunction)o[1]); return o; }
            case 32: throw new InvalidOperationException("thrown by op");
            case 33: if (rnd.Next(3) == 0 && !noDispose) return Kill(x); return null;
            case 34: { var t = e.Global.Get<string, IThing>("thing"); x.things.Add(t); return t.Add(1); }
            case 35: if (x.things.Count > 0) { var t = Pick(x.things); if (rnd.Next(4) == 0) { ((IDisposable)t).Dispose(); return t; } t.Name = "a"; return t.Name + t.Add(2); } return null;
            case 36: Obj.SFire(); return null;
            case 37: { var o = new Obj { next = new Obj() }; e.Global.Set("cso", o); return o; }
            case 38: { e.Interrupt(); return null; }
            case 39: if (limits) { if (rnd.Next(2) == 0) e.InstructionLimit = rnd.Next(4) == 0 ? 0 : rnd.Next(200, 100000); else e.TimeLimit = TimeSpan.FromMilliseconds(rnd.Next(3) == 0 ? 0 : rnd.Next(1, 60)); } return null;
            case 40: if (limits && !jit) { e.MemoryLimit = rnd.Next(3) == 0 ? 0 : e.MemoryUsed + rnd.Next(100000); } return null;
            case 41: { var f = Pick(x.funcs); var env = e.NewTable(); env.SetMetaTable(Pick(x.tables)); f.SetEnv(e.Global); return env; }
            case 42: { var o = Val(x); return Pick(x.funcs).Func<object, object>(o); }
            case 43: Pick(x.funcs).Action<object, object>(Val(x), Val(x)); return null;
            case 44: { GC.Collect(); return null; }
            case 45: { var env = e.NewTable(); env.SetMetaTable((LuaTable)e.Global.Get<LuaTable>("gmt")); return e.DoString("return CS and ctx[" + (1 + rnd.Next(nc)) + "](...)", "c", env); }
            case 46: return Pick(x.tables).Cast<IThing>();
            case 48: {
#if XLUA_MEMORY_DIAGNOSTICS
                var sn = e.TakeMemorySnapshot(rnd.Next(2) == 0 ? new LuaMemorySnapshotOptions { FullGc = rnd.Next(2) == 0, CollectCSharpGarbage = rnd.Next(4) == 0, MaxObjects = rnd.Next(3) == 0 ? rnd.Next(300) : 0 } : null); return sn.Report(3).Length;
#else
                return null;
#endif
            }
            case 49: { var c = e.Global.Get<string, LuaFunction>("prof"); return c.Call(rnd.Next(3)); }
            case 50: { e.AddLoader((ref string p) => { if (p.StartsWith("n")) return Encoding.UTF8.GetBytes("return CS.Life.Op()"); return null; }); return null; }
            case 51: { var f = Pick(x.funcs); return f.Equals(Pick(x.funcs)); }
            case 47: { return Pick(x.tables).Cast<List<int>>(); }
        }
        return null;
    }

    static object Kill(Env x)
    {
        T(" dispose env" + x.id);
        if (depth <= 1) { foreach (var d in x.dels) { var b = d.Target as IDisposable; if (b != null) b.Dispose(); } if (rnd.Next(2) == 0) x.dels.Clear(); Obj.SClear(); }
        x.e.Dispose();
        envs.Remove(x); old.Add(x); if (old.Count > 3) old.RemoveAt(0);
        if (envs.Count == 0) NewEnv();
        return true;
    }

    public static int Main(string[] args)
    {
        if (args.Length > 3) args3 = args[3]; lua = System.IO.File.ReadAllText(args[0]);
        int from = int.Parse(args[1]), to = int.Parse(args[2]);
        limits = args.Length > 3 && args[3].Contains("limits");
        trace = args.Length > 3 && args[3].Contains("trace");
        jit = args.Length > 3 && args[3].Contains("jit");
        int steps = 60; intr = args.Length > 3 && args[3].Contains("intr"); if (intr) { var th = new Thread(Interrupter); th.IsBackground = true; th.Start(); }
        for (seed = from; seed < to; seed++) {
            rnd = new Random(seed); envs.Clear(); old.Clear(); depth = 0; count = 0;
            Console.WriteLine("seed " + seed); Console.Out.Flush();
            maxDepth = 0; budget = 0; NewEnv(); if (rnd.Next(2) == 0) NewEnv();
            for (int i = 0; i < steps; i++) { budget = 40; maxDepth = 1 + rnd.Next(14); try { Op(); } catch (Exception ex) { Note("top", ex); } }
            budget = 30; maxDepth = 6;
            foreach (var x in envs.ToArray()) {
                depth = 1;
                x.dels.AddRange(x.dropped);
                foreach (var d in x.dels) { var b = d.Target as IDisposable; if (b != null) b.Dispose(); }
                x.dels.Clear();
                for (int tries = 1; ; tries++) {
                    try { Obj.ClearAll(); x.e.Dispose(); break; }
                    catch (Exception ex) {
                        if (tries == 100) { Console.WriteLine("LIFE_FAIL seed " + seed + ": an env stays open: " + ex); return 3; }
                        GC.Collect(); GC.WaitForPendingFinalizers();
                    }
                }
                depth = 0;
            }
        }
        foreach (var kv in seen) Console.WriteLine(kv.Value + "\t" + kv.Key);
        Console.Write(log);
        Console.WriteLine("LIFE_OK " + from + ".." + to);
        Console.Out.Flush();
        return 0;
    }
}
