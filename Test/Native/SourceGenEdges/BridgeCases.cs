// The configuration that gives the cases of Test/Native/BridgeRegression
// source-generated wrappers (source_gen_edges.py): the same rules must hold as
// through emitted wrappers and reflection.
using XLua;

[assembly: LuaCallCSharp(typeof(BridgeRegression.Reader), typeof(BridgeRegression.Reader2), typeof(BridgeRegression.Reader3),
    typeof(BridgeRegression.Money), typeof(BridgeRegression.Box<int>), typeof(BridgeRegression.IntBox),
    typeof(BridgeRegression.Thrower), typeof(BridgeRegression.Narrow), typeof(BridgeRegression.Wide),
    typeof(System.Text.Encoding), typeof(System.Text.UTF8Encoding), typeof(System.Text.ASCIIEncoding))]

namespace BridgeRegression
{
    // C# calls the overload of the nearest class that takes the arguments, so
    // new Narrow().F("x") is F(object). Lua picks the best match among all, as
    // reflection does, and the wrapper's call must reach that one.
    public class Wide
    {
        public string F(string s) { return "Wide.F(string)"; }
        public string F(int a, int b) { return "Wide.F(int,int)"; }
        public virtual string V(string s) { return "Wide.V(string)"; }
    }

    public class Narrow : Wide
    {
        public string F(object o) { return "Narrow.F(object)"; }
        public string V(int a) { return "Narrow.V(int)"; }
    }

    public static class InheritedOverloadsAreScored
    {
        public static void Run()
        {
            using (var env = new LuaEnv())
            {
                System.Func<string, object> lua = code => env.DoString("local n = CS.BridgeRegression.Narrow() return " + code)[0];
                Expect.Equal("F('x') is the inherited F(string)", lua("n:F('x')"), "Wide.F(string)");
                Expect.Equal("F(1, 2) is inherited", lua("n:F(1, 2)"), "Wide.F(int,int)");
                Expect.Equal("F(true) is the declared F(object)", lua("n:F(true)"), "Narrow.F(object)");
                Expect.Equal("V('x') is inherited", lua("n:V('x')"), "Wide.V(string)");
                Expect.Equal("V(1) is declared", lua("n:V(1)"), "Narrow.V(int)");
            }
        }
    }
}
