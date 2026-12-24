using System;
using System.Runtime.InteropServices;
using XLua;
namespace R {
    // S1: two additional properties over one field, another field hidden: sizes match (8 <= 8)
    [GCOptimize] public struct Sized { float a; float hidden;
        public Sized(float a, float h) { this.a = a; hidden = h; }
        [AdditionalProperties] public float A { get { return a; } set { a = value; } }
        [AdditionalProperties] public float Twice { get { return a * 2; } set { a = value / 2; } }
        public float Hidden() { return hidden; } }
    // S2: explicit layout, hidden int overlapped by two public shorts of other order: fine. Hidden long partly overlapped.
    [GCOptimize, StructLayout(LayoutKind.Explicit)] public struct Part { [FieldOffset(0)] public int Lo; [FieldOffset(0)] long all;
        public Part(long v) { Lo = 0; all = v; } public long All() { return all; } }
    // S3: explicit layout, hidden field after the public one (no overlap)
    [GCOptimize, StructLayout(LayoutKind.Explicit)] public struct After { [FieldOffset(0)] public int X; [FieldOffset(4)] int y;
        public After(int x, int y) { X = x; this.y = y; } public int Y() { return y; } }
    // S4: additional auto-property with a private setter
    [GCOptimize] public struct PrivSet { public int Open; [AdditionalProperties] public int P { get; private set; }
        public PrivSet(int o, int p) { Open = o; P = p; } }
    // S5: hidden field covered by an overlapping public field of a bigger struct size
    [GCOptimize, StructLayout(LayoutKind.Explicit)] public struct Cover { [FieldOffset(0)] public long Wide; [FieldOffset(4)] int inner;
        public Cover(int i) { Wide = 0; inner = i; } public int Inner() { return inner; } }
    // S6: generic struct instance
    public struct Pair<T> { public T First; T second; public Pair(T a, T b) { First = a; second = b; } public T Second() { return second; } }
    // S7: readonly public fields
    [GCOptimize] public readonly struct RO { public readonly int X; public RO(int x) { X = x; } }
    // S8: nested packable with hidden inside a public field
    [GCOptimize] public struct Outer { public Sized In; public int Z; }
    // S9: bool/char/enum fields and a hidden static/const
    public enum E : byte { A, B = 200 }
    [GCOptimize] public struct Mixed { public bool B; public char C; public E En; const int K = 3; static int s = 4; public byte Y; public static int S() { return s + K; } }
    [LuaCallCSharp] public static class Api {
        public static Sized Sized(Sized v) { return v; }
        public static float SizedHidden(Sized v) { return v.Hidden(); }
        public static Part Part(Part v) { return v; } public static long PartAll(Part v) { return v.All(); }
        public static After After(After v) { return v; } public static int AfterY(After v) { return v.Y(); }
        public static PrivSet PrivSet(PrivSet v) { return v; } public static int PrivSetP(PrivSet v) { return v.P; }
        public static Cover Cover(Cover v) { return v; } public static int CoverInner(Cover v) { return v.Inner(); }
        public static RO RO(RO v) { return v; } public static int ROX(RO v) { return v.X; }
        public static Outer Outer(Outer v) { return v; } public static float OuterHidden(Outer v) { return v.In.Hidden(); }
        public static Mixed Mixed(Mixed v) { return v; } public static string MixedS(Mixed v) { return v.B + "," + (int)v.C + "," + v.En + "," + v.Y; }
        public static Sized MakeSized() { return new Sized(1, 7); }
        public static Part MakePart() { return new Part(0x1122334455667788); }
        public static After MakeAfter() { return new After(1, 9); }
        public static PrivSet MakePrivSet() { return new PrivSet(1, 5); }
        public static Cover MakeCover() { return new Cover(77); }
        public static Outer MakeOuter() { return new Outer { In = new Sized(1, 7), Z = 3 }; }
        public static Mixed MakeMixed() { return new Mixed { B = true, C = 'x', En = E.B, Y = 255 }; }
    }
    public static class Prog {
        public static int Run(LuaEnv env) {
            int bad = 0;
            Action<string, string, string> check = (name, want, code) => {
                string got; try { var r = env.DoString(code, name); got = r == null || r.Length == 0 ? "<none>" : Convert.ToString(r[0], System.Globalization.CultureInfo.InvariantCulture); } catch (Exception e) { got = "EXC " + e.Message.Split('\n')[0]; }
                if (got != want) bad++;
                Console.WriteLine((got == want ? "ok   " : "FAIL ") + name + ": " + got + (got == want ? "" : " (want " + want + ")")); };
            check("S1 size heuristic keeps hidden", "7", "local A = CS.R.Api return A.SizedHidden(A.Sized(A.MakeSized()))");
            check("S2 partly overlapped long", (0x1122334455667788).ToString(), "local A = CS.R.Api return A.PartAll(A.Part(A.MakePart()))");
            check("S3 hidden after public", "9", "local A = CS.R.Api return A.AfterY(A.After(A.MakeAfter()))");
            check("S4 private setter", "5", "local A = CS.R.Api return A.PrivSetP(A.PrivSet(A.MakePrivSet()))");
            check("S5 covered by wide", "77", "local A = CS.R.Api return A.CoverInner(A.Cover(A.MakeCover()))");
            check("S7 readonly", "4", "local A = CS.R.Api return A.ROX(A.RO(CS.R.RO(4)))");
            check("S8 nested hidden", "7", "local A = CS.R.Api return A.OuterHidden(A.Outer(A.MakeOuter()))");
            check("S9 mixed", "True,120,B,255", "local A = CS.R.Api return A.MixedS(A.Mixed(A.MakeMixed()))");
            check("S9 mixed from table", "True,120,B,255", "local A = CS.R.Api return A.MixedS({B = true, C = 120, En = CS.R.E.B, Y = 255})");
            Console.WriteLine(bad == 0 ? "ALL OK" : bad + " FAILED");
            return bad;
        }
    }
}

public static class Fixture { public static void Run(XLua.LuaEnv env) { R.Prog.Run(env); } }
