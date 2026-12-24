using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Text; using UnityEngine; using XLua;
namespace OldGame
{
    public delegate int OnDamage(int amount, string from);
    public enum Element { None, Fire, Ice }
    public struct Cell { public int x; public int y; public float cost; }
    public interface IPanel { string title { get; set; } void Open(int id); }
    public class HeroData { public int hp; public string name; public List<int> items; public Dictionary<string, int> stats; }

    public class Hero
    {
        public int Hp = 100; public float Speed = 1.5f; public long Id = 1234567890123456789; public string Name = "hero"; public Vector3 Pos; public Element Kind = Element.Fire;
        public Cell Where; public byte Level = 1; public Action<int> Callback; public event Action<int> OnHurt; int secret = 42;
        public void Hit(int damage) { Hp -= damage; if (OnHurt != null) OnHurt(damage); }
        public string Over(int a) { return "int"; } public string Over(double a) { return "double"; } public string Over(string a) { return "string"; }
        public string Kindly(Element e) { return e.ToString(); }
        public bool Find(string key, out int value, ref int count) { value = key.Length; count++; return true; }
        public void Move(Vector3 to, float time = 1) { Pos = to; Speed = time; }
        public string Params(string f, params object[] args) { return string.Format(f, args); }
        public string Take(object o) { return o == null ? "null" : o.GetType().Name + ":" + o; }
        public string Bytes(byte[] b) { return b == null ? "null" : BitConverter.ToString(b); }
        public Cell Next(Cell c) { c.x++; return c; }
        public Dictionary<string, int> Stats = new Dictionary<string, int> { { "str", 5 }, { "dex", 7 } };
        public List<int> Items = new List<int> { 3, 1, 2 };
        public int[] Slots = { 4, 5, 6 };
        public void Say(string s, Action<string> done) { done(s + "!"); }
        public void SetActive(bool on) { Name = on ? "on" : "off"; }
        public ulong Big = ulong.MaxValue;
        public IEnumerator Walk() { yield return null; }
    }
    public class Shop { public int Price(int id) { return id * 10; } public string Title { get { return "shop"; } } public static int Tax(int a) { return a / 10; } }

    public class Manager : MonoBehaviour
    {
        public static LuaEnv env; public static string Folder; Action luaUpdate;
        static byte[] Load(ref string path) { string file = Folder + "/" + path.Replace('.', '/') + ".lua.txt"; if (!File.Exists(file)) return null; path = file.Substring(Folder.Length + 1); return File.ReadAllBytes(file); }
        static void Show(string step, Func<object> run) { string text; try { object o = run(); text = o == null ? "nil" : Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture); } catch (Exception e) { text = "THROWS " + e.GetType().Name + ": " + e.Message.Split('\n')[0]; } Debug.Log("C# " + step + " => " + text); }
        public void Run()
        {
            env = new LuaEnv(); env.AddLoader(Load);
            env.Global.Set("hero", new Hero()); env.Global.Set("shop", new Shop());
            Show("start", () => { env.DoString("require 'main'"); return "ok"; });
            foreach (string module in new[] { "loopvar", "ui.panel", "utf8bom" }) { string m = module; Show("module " + m, () => { env.DoString("require '" + m + "'"); return "ok"; }); }
            var G = env.Global;
            Show("Get<int>", () => G.Get<int>("count")); Show("Get<int> missing", () => G.Get<int>("nothing")); Show("Get<string> missing", () => G.Get<string>("nothing"));
            Show("Get<int> of 2.5", () => G.Get<int>("half")); Show("Get<int> of '12'", () => G.Get<int>("text")); Show("Get<bool> of 1", () => G.Get<bool>("count")); Show("Get<string> of 3", () => G.Get<string>("count"));
            Show("Get<class>", () => { var d = G.Get<HeroData>("data"); return d.hp + d.name + d.items.Count + d.stats["a"]; });
            Show("Get<List>", () => string.Join(",", G.Get<List<int>>("numbers"))); Show("Get<Dictionary>", () => G.Get<Dictionary<string, int>>("dict").Count);
            Show("Get<interface>", () => { var p = G.Get<IPanel>("panel"); p.Open(3); return p.title; });
            Show("Get<LuaTable>", () => { var t = G.Get<LuaTable>("data"); return t.Get<string>("name") + t.GetInPath<int>("stats.a") + t.Length; });
            Show("LuaFunction.Call", () => { object[] r = G.Get<LuaFunction>("add").Call(1, 2); return r[0].GetType().Name + r[0]; });
            Show("LuaFunction.Func", () => G.Get<LuaFunction>("add").Func<int, int, int>(1, 2));
            Show("Func<double>", () => G.Get<Func<double, double, double>>("add")(1, 2.5)); Show("OnDamage", () => G.Get<OnDamage>("damage")(3, "orc")); Show("OnDamage missing", () => G.Get<OnDamage>("nothing") == null);
            Show("Get<Action>", () => { luaUpdate = G.Get<Action>("update"); luaUpdate(); return G.Get<int>("updates"); });
            Show("DoString results", () => { object[] r = env.DoString("return 1, 2.0, 'a', true, nil, {}"); return r.Length + r[0].GetType().Name + r[1].GetType().Name + r[4]; });
            Show("DoString(env)", () => { var t = env.NewTable(); var mt = env.NewTable(); mt.Set("__index", G); t.SetMetaTable(mt); mt.Dispose(); env.DoString("x = 5 function show() return x end", "chunk", t); return t.Get<int>("x") + " " + (G.Get<object>("x") == null); });
            Show("syntax error", () => env.DoString("local a = = 1", "bad")); Show("runtime error", () => env.DoString("local t = nil; t.x = 1", "bad"));
            Show("error in C#", () => env.DoString("hero:Say('a', nil)", "bad")); Show("ForEach", () => { int n = 0; G.Get<LuaTable>("dict").ForEach<string, int>((k, v) => n += v); return n; });
            Show("Memroy", () => env.Memroy > 0); Show("GC", () => { env.GC(); env.FullGc(); env.GcPause = 150; env.GcStepmul = 200; env.Tick(); return "ok"; });
            Show("DelegateBridge.Gen_Flag", () => DelegateBridge.Gen_Flag); 
            StartCoroutine(env.Global.Get<LuaTable>("co").Get<LuaFunction>("make").Func<int, IEnumerator>(0));
            for (int i = 0; i < 5; i++) MonoBehaviour.Advance();
            Show("events after coroutine", () => G.Get<int>("steps"));
            Show("Dispose with delegate", () => { env.Dispose(); return "disposed"; });
            Show("Dispose", () => { Drop(); env.Dispose(); return "disposed"; });
        }
        void Drop() { luaUpdate = null; }
    }
    public static class Program { public static int Main(string[] a) { Manager.Folder = AppDomain.CurrentDomain.BaseDirectory + "/Lua"; new GameObject("m").AddComponent<Manager>().Run(); return 0; } }
}
