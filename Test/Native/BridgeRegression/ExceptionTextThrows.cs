// A C# exception whose Message (and so ToString) throws. The callbacks build
// the Lua error as "c# exception:" + e inside their catch block; the second
// exception left the callback through Lua's C frames: on .NET the process
// ended, on Mono pcall never saw an error and the LuaEnv could not be
// disposed any more. Now the text falls back to the exception's type.
using System;
using XLua;

namespace BridgeRegression
{
    public class BadMessageException : Exception
    {
        public override string Message { get { throw new InvalidOperationException("Message getter failed"); } }
    }

    [CSharpCallLua]
    public delegate int ThrowingCallback(int x);

    public class Thrower
    {
        public int field;
        public static void Fail() { throw new BadMessageException(); }
        public int Prop { get { throw new BadMessageException(); } set { throw new BadMessageException(); } }
        public int this[int i] { get { throw new BadMessageException(); } }
        public Thrower() { }
        public Thrower(int x) { throw new BadMessageException(); }
        public static ThrowingCallback Callback = x => { throw new BadMessageException(); };
        public override string ToString() { throw new BadMessageException(); }
        public static Thrower operator +(Thrower a, Thrower b) { throw new BadMessageException(); }
    }

    public static class ExceptionTextThrows
    {
        public static void Run()
        {
            var env = new LuaEnv();
            env.AddLoader((ref string name) => { if (name == "bad_loader") throw new BadMessageException(); return null; });
            var cases = new[]
            {
                new[] { "a static method", "CS.BridgeRegression.Thrower.Fail()" },
                new[] { "a constructor", "CS.BridgeRegression.Thrower(1)" },
                new[] { "a property getter", "return CS.BridgeRegression.Thrower().Prop" },
                new[] { "a property setter", "CS.BridgeRegression.Thrower().Prop = 1" },
                new[] { "an indexer", "return CS.BridgeRegression.Thrower()[1]" },
                new[] { "a delegate", "CS.BridgeRegression.Thrower.Callback(1)" },
                new[] { "tostring", "return tostring(CS.BridgeRegression.Thrower())" },
                new[] { "an operator", "return CS.BridgeRegression.Thrower() + CS.BridgeRegression.Thrower()" },
                new[] { "a loader", "require('bad_loader')" },
            };
            foreach (var c in cases)
            {
                object[] r = null;
                string escaped = null;
                try
                {
                    r = env.DoString("local ok, err = pcall(function() " + c[1] + " end) return ok, tostring(err)");
                }
                catch (Exception e)
                {
                    escaped = e.GetType().Name;
                }
                Expect.Equal(c[0] + ": the exception stays inside pcall", escaped, null);
                if (r != null)
                {
                    Expect.Equal(c[0] + ": pcall fails", r[0], false);
                    Expect.True(c[0] + ": the error names the exception's type", ((string)r[1]).Contains("BadMessageException"),
                        ((string)r[1]).Split('\n')[0]);
                }
            }
            Expect.Equal("the LuaEnv still works", Convert.ToInt32(env.DoString("return 1 + 1")[0]), 2);
            env.Dispose();
            Expect.True("the LuaEnv can be disposed", true);
        }
    }
}
