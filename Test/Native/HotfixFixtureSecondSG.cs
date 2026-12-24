// Second assembly of hotfix_check.py's source generator case
// (HotfixFixture.SecondSG.dll, docs/design/source-generator.md section 6,
// milestone M7). It references HotfixFixture.exe, which holds xLua, and is
// compiled with the xLua source generator, which writes its HotfixBridges:
// the injector then calls the bridges directly and gives IntKey types ids of
// this assembly's own slots. It is configured with [Hotfix] on the types,
// which the injector used to ignore outside the xLua assembly, and with the
// assembly-level forms: one type per attribute, and several types in one
// attribute, also with flags. HotfixFixture.exe loads it in its "multi-sg" mode.
using System;
using XLua;

[assembly: Hotfix(typeof(HotfixFixture.SecondSG.ByAssembly))]
[assembly: Hotfix(typeof(HotfixFixture.SecondSG.ByList), typeof(HotfixFixture.SecondSG.ByListToo))]
[assembly: Hotfix(HotfixFlag.IntKey, typeof(HotfixFixture.SecondSG.ByListKeyed), typeof(HotfixFixture.SecondSG.ByListKeyedToo))]

namespace HotfixFixture.SecondSG
{
    [Hotfix(HotfixFlag.IntKey)]
    public class RemoteKeyed
    {
        public int Neg(int a) { return a; }
        public string Name(string s) { return s; }
    }

    // Inline: patched through DelegateBridge's generic calls, which the
    // injector used to skip outside the xLua assembly.
    [Hotfix(HotfixFlag.Inline)]
    public class RemoteInline
    {
        public int Twice(int a) { return a; }
    }

    [Hotfix]
    public class RemoteGeneric
    {
        // A generic method takes the same generic path.
        public T Echo<T>(T value) { return value; }
        public int Plain(int a, int b) { return a - b; }
    }

    [Hotfix]
    public struct RemoteVec
    {
        public int X;
        public int Get() { return X; }
    }

    public class ByAssembly
    {
        public int Mul(int a, int b) { return a * b + 1; }
    }

    public class ByList
    {
        public int Add(int a, int b) { return a + b; }
    }

    public class ByListToo
    {
        public int Sub(int a, int b) { return a - b; }
    }

    public class ByListKeyed
    {
        public int Neg(int a) { return a; }
    }

    public class ByListKeyedToo
    {
        public string Name(string s) { return s; }
    }

    // C# `in` and C# 12 `ref readonly` parameters are inputs only: a patch's
    // extra Lua result is never written back into them, as it is into `ref`.
    // Only this assembly can declare them, because only Roslyn compiles it
    // (hotfix_check.py builds it at C# 12); mcs, which builds the main fixture
    // in most steps, compiles `in` as by value and has no `ref readonly`. The
    // parameters of the virtual methods carry modreq(InAttribute).
    [Hotfix]
    public class RemoteReadonlyArgs
    {
        public int In(in int x) { return x; }
        public int RefReadonly(ref readonly int x) { return x; }
        public int Ref(ref int x) { return x; }
        public virtual int InVirtual(in int x) { return x; }
        public virtual int RefReadonlyVirtual(ref readonly int x) { return x; }
    }

    [Hotfix(HotfixFlag.IntKey)]
    public class RemoteReadonlyArgsKeyed
    {
        public int In(in int x) { return x; }
        public int RefReadonly(ref readonly int x) { return x; }
        public int Ref(ref int x) { return x; }
        public virtual int InVirtual(in int x) { return x; }
        public virtual int RefReadonlyVirtual(ref readonly int x) { return x; }
    }

    // Overrides under a generic base class chain: the base proxy that
    // `base(self):Who()` calls must name the base as the class chain closes
    // it, not with the type arguments of the class in between. The injector
    // used to call GenBase<int>.Who for GenLeaf (a GenBase<string>), and
    // GenBase<int, string>.Who, a type that does not exist, for GenLeaf2.
    public class GenBase<X>
    {
        public virtual string Who() { return "GenBase<" + typeof(X).Name + ">"; }
    }
    public class GenMid<T> : GenBase<string> { }
    public class GenMid2<T, U> : GenBase<U> { }
    public class GenMid3<T> : GenBase<T[]> { }
    public class GenMid4<T> : GenMid2<T, System.Collections.Generic.List<T>> { }

    [Hotfix]
    public class GenLeaf : GenMid<int> { public override string Who() { return "GenLeaf"; } }
    [Hotfix]
    public class GenLeaf2 : GenMid2<int, string> { public override string Who() { return "GenLeaf2"; } }
    [Hotfix]
    public class GenLeaf3 : GenMid3<int> { public override string Who() { return "GenLeaf3"; } }
    [Hotfix]
    public class GenLeaf4 : GenMid4<int> { public override string Who() { return "GenLeaf4"; } }

    // Methods that no hotfix bridge can carry: a ref struct parameter and a
    // by-reference return. The source generator writes no bridge for them, so
    // the injector must leave them alone, say so, and inject the rest of the
    // type and of the assembly. It used to stop the whole assembly ("can not
    // find delegate") for the plain type, and to write calls that no runtime
    // accepts (InParam<ref struct>) for the Inline and the generic type. An
    // `init` accessor returns `void modreq(IsExternalInit)`: it is injected
    // as the `void` method it is.
    public ref struct RemoteRefStruct
    {
        public int V;
    }

    [Hotfix]
    public class RemoteOdd
    {
        int field = 7;
        public int TakeRefStruct(RemoteRefStruct s) { return s.V; }
        public ref int RefReturn() { return ref field; }
        public int VarArgs(__arglist) { return 9; }
        public int Init { get; init; }
        public int Good(int a) { return a; }
    }

    [Hotfix(HotfixFlag.Inline)]
    public class RemoteOddInline
    {
        int field = 7;
        public int TakeRefStruct(RemoteRefStruct s) { return s.V; }
        public ref int RefReturn() { return ref field; }
        public int Init { get; init; }
        public int Good(int a) { return a; }
    }

    [Hotfix]
    public class RemoteOddGeneric<T>
    {
        int field = 7;
        public int TakeRefStruct(RemoteRefStruct s) { return s.V; }
        public ref int RefReturn() { return ref field; }
        public int Init { get; init; }
        public int Good(int a) { return a; }
    }

    // Calls them for HotfixFixture.exe, which cannot pass a ref struct through reflection.
    public static class RemoteOddProbe
    {
        public static string Plain()
        {
            var o = new RemoteOdd { Init = 4 };
            o.RefReturn() += 1;
            return o.TakeRefStruct(new RemoteRefStruct { V = 3 }) + "," + o.RefReturn() + "," + o.Init + "," + o.Good(2);
        }

        public static string Inline()
        {
            var o = new RemoteOddInline { Init = 4 };
            o.RefReturn() += 1;
            return o.TakeRefStruct(new RemoteRefStruct { V = 3 }) + "," + o.RefReturn() + "," + o.Init + "," + o.Good(2);
        }

        public static string Generic()
        {
            var o = new RemoteOddGeneric<string> { Init = 4 };
            o.RefReturn() += 1;
            return o.TakeRefStruct(new RemoteRefStruct { V = 3 }) + "," + o.RefReturn() + "," + o.Init + "," + o.Good(2);
        }
    }

    [Hotfix(HotfixFlag.Inline)]
    public class RemoteReadonlyArgsInline
    {
        public int In(in int x) { return x; }
        public int RefReadonly(ref readonly int x) { return x; }
        public int Ref(ref int x) { return x; }
        public virtual int InVirtual(in int x) { return x; }
        public virtual int RefReadonlyVirtual(ref readonly int x) { return x; }
    }

    // A constructor hotfix goes in before every `ret`, and the branches to an old
    // `ret` move to the hotfix. With -optimize+, as players are compiled, the
    // empty case 2 and the default of this switch jump straight to the `ret`:
    // a switch has an array of targets, which the injector did not redirect, so
    // those two cases returned without the patch.
    [Hotfix]
    public class RemoteCtorSwitch
    {
        public int V;
        public RemoteCtorSwitch(int k)
        {
            switch (k)
            {
                case 0: V = 10; break;
                case 1: V = 11; break;
                case 2: break;
                case 3: V = 13; break;
                case 4: V = 14; break;
            }
        }
    }

    [Hotfix(HotfixFlag.Inline)]
    public class RemoteCtorSwitchInline
    {
        public int V;
        public RemoteCtorSwitchInline(int k)
        {
            switch (k)
            {
                case 0: V = 10; break;
                case 1: V = 11; break;
                case 2: break;
                case 3: V = 13; break;
                case 4: V = 14; break;
            }
        }
    }

    // `params` called with a null array: no arguments for Lua in every mode.
    // The Inline bridge read the array's Length and threw NullReferenceException.
    [Hotfix]
    public class RemoteParams
    {
        public int Count(params int[] a) { return a == null ? -1 : a.Length; }
    }

    [Hotfix(HotfixFlag.Inline)]
    public class RemoteParamsInline
    {
        public int Count(params int[] a) { return a == null ? -1 : a.Length; }
    }

    public static class RemoteCtorProbe
    {
        public static string Switch()
        {
            var text = "";
            for (int k = 0; k < 6; k++) text += (k == 0 ? "" : ",") + new RemoteCtorSwitch(k).V;
            return text;
        }

        public static string SwitchInline()
        {
            var text = "";
            for (int k = 0; k < 6; k++) text += (k == 0 ? "" : ",") + new RemoteCtorSwitchInline(k).V;
            return text;
        }

        public static string ParamsNull()
        {
            string inline;
            try { inline = new RemoteParamsInline().Count(null).ToString(); }
            catch (System.Exception e) { inline = e.GetType().Name; }
            return new RemoteParams().Count(null) + "," + new RemoteParams().Count(1, 2) + "," + inline + "," + new RemoteParamsInline().Count(1, 2);
        }
    }
}

namespace System.Runtime.CompilerServices
{
    // For the `init` accessors above; the class library this is compiled against has none.
    internal static class IsExternalInit { }
}
