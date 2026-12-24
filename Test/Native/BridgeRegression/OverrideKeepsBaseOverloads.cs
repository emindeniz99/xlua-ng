// A class that overrides one overload of a method must still offer the
// overloads it inherits. The method table of a type held only the overloads
// the type declares, and a call with fewer arguments was completed with
// defaults: Reader2():G('abc') ran G(bytes, 0, 0) of the override instead of
// the inherited G(bytes), and on Mono Encoding.UTF8:GetString('abc') returned
// "" for the same reason. In C# an override is not a new member of the derived
// class: overload resolution sees the whole set.
using XLua;

namespace BridgeRegression
{
    public class Reader
    {
        public virtual string G(byte[] b) { return "G(byte[]):" + b.Length; }
        public virtual string G(byte[] b, int index, int count) { return "G(byte[],int,int):" + b.Length + "," + index + "," + count; }
        public string H(int a) { return "Reader.H(int)"; }
        public string H(string a) { return "Reader.H(string)"; }
        public static string S(int a) { return "Reader.S(int)"; }
    }

    public class Reader2 : Reader
    {
        public override string G(byte[] b, int index, int count) { return "Reader2.G(byte[],int,int):" + b.Length + "," + index + "," + count; }
        // A new overload next to inherited ones: C# looks at the derived class first, and so does xLua.
        public string H(double a, double b) { return "Reader2.H(double,double)"; }
    }

    public class Reader3 : Reader2
    {
        public override string G(byte[] b) { return "Reader3.G(byte[]):" + b.Length; }
        // Hides the inherited H(int): the derived one wins.
        public new string H(int a) { return "Reader3.H(int)"; }
    }

    // A struct: the inherited overload is ValueType's, called on a boxed value.
    public struct Money
    {
        public int cents;
        public string ToString(string unit) { return cents + unit; }
        public bool Equals(Money other) { return cents == other.cents; }
    }

    public class Box<T>
    {
        public virtual string Put(T value) { return "Box.Put(T):" + value; }
        public string Put(T value, int times) { return "Box.Put(T,int):" + value + "x" + times; }
        public static string Kind() { return "Box.Kind()"; }
        public static string Kind(int a) { return "Box.Kind(int)"; }
    }

    public class IntBox : Box<int>
    {
        public override string Put(int value) { return "IntBox.Put(int):" + value; }
        public static string Kind(string a) { return "IntBox.Kind(string)"; }
    }

    public static class OverrideKeepsBaseOverloads
    {
        public static void Run()
        {
            var env = new LuaEnv();
            System.Func<string, string> lua = code => (string)env.DoString(
                "local ok, v = pcall(function() return " + code + " end) return ok and tostring(v) or 'error: ' .. tostring(v):match('^[^\\n]*')")[0];
            const string R = "CS.BridgeRegression.";
            Expect.Equal("Reader2:G(bytes) is the inherited overload", lua(R + "Reader2():G('abc')"), "G(byte[]):3");
            Expect.Equal("Reader2:G(bytes, 1, 2) is the override", lua(R + "Reader2():G('abc', 1, 2)"), "Reader2.G(byte[],int,int):3,1,2");
            Expect.Equal("Reader3:G(bytes) is its own override", lua(R + "Reader3():G('abc')"), "Reader3.G(byte[]):3");
            Expect.Equal("Reader3:G(bytes, 1, 2) is the override of the class between", lua(R + "Reader3():G('abc', 1, 2)"),
                "Reader2.G(byte[],int,int):3,1,2");
            Expect.Equal("Reader:G(bytes) is unchanged", lua(R + "Reader():G('abc')"), "G(byte[]):3");
            Expect.Equal("Reader2:H(1, 2) is the new overload", lua(R + "Reader2():H(1, 2)"), "Reader2.H(double,double)");
            Expect.Equal("Reader2:H('x') is inherited", lua(R + "Reader2():H('x')"), "Reader.H(string)");
            Expect.Equal("Reader3:H(1) is the hiding method", lua(R + "Reader3():H(1)"), "Reader3.H(int)");
            Expect.Equal("Reader3:H('x') is inherited", lua(R + "Reader3():H('x')"), "Reader.H(string)");
            Expect.Equal("a struct's own overload", lua("(function() local m = " + R + "Money() m.cents = 5 return m:ToString('c') end)()"), "5c");
            Expect.Equal("a struct's inherited ToString()", lua(R + "Money():ToString()"), "BridgeRegression.Money");
            Expect.Equal("a struct's inherited Equals(object)", lua(R + "Money():Equals('x')"), "false");
            Expect.Equal("IntBox:Put(1) is the override", lua(R + "IntBox():Put(1)"), "IntBox.Put(int):1");
            Expect.Equal("IntBox:Put(1, 2) is inherited from the generic base", lua(R + "IntBox():Put(1, 2)"), "Box.Put(T,int):1x2");
            Expect.Equal("IntBox.Kind('x') is its own static method", lua(R + "IntBox.Kind('x')"), "IntBox.Kind(string)");
            Expect.Equal("IntBox.Kind(1) is the inherited static method", lua(R + "IntBox.Kind(1)"), "Box.Kind(int)");
            Expect.Equal("IntBox.Kind() is the inherited static method", lua(R + "IntBox.Kind()"), "Box.Kind()");
            Expect.Equal("Encoding.UTF8:GetString(bytes)", lua("CS.System.Text.Encoding.UTF8:GetString('abc')"), "abc");
            Expect.Equal("Encoding.UTF8:GetString(bytes, 1, 3)", lua("CS.System.Text.Encoding.UTF8:GetString('abcdef', 1, 3)"), "bcd");
            Expect.Equal("Encoding.ASCII:GetString(bytes)", lua("CS.System.Text.Encoding.ASCII:GetString('abc')"), "abc");
            Expect.Equal("#Encoding.UTF8:GetBytes(string)", lua("#CS.System.Text.Encoding.UTF8:GetBytes('abc')"), "3");
            env.Dispose();
        }
    }
}
