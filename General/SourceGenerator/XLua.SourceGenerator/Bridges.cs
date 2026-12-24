// Delegate and interface bridges (docs/design/source-generator.md, section 2
// rows 4 and 5, section 5.4, milestone M3): the C# of the legacy templates
// LuaDelegateBridge.tpl.txt and LuaInterfaceBridge.tpl.txt, for the
// [CSharpCallLua] delegates and interfaces of the assembly.
//
// - Delegate bridges are static methods __Gen_Delegate_Imp<k>(this
//   DelegateBridge, ...) of an internal Bridges class, one per signature
//   (SignatureKey), registered per delegate type as a delegate closed over the
//   Lua function's bridge: b.Delegate(typeof(D), x => new D(x.__Gen_Delegate_Imp<k>)).
//   Delegate.Target is therefore the DelegateBridge, as with the legacy bridges.
// - Interface bridges are internal sealed classes deriving from LuaBase that
//   implement the interface explicitly, registered with b.InterfaceBridge.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace XLua.SourceGenerator
{
    internal enum KeyPurpose
    {
        DelegateBridge,   // the legacy delegate bridge comparer (Generator.cs MethodInfoSimulationComparer)
        Hotfix,           // the legacy hotfix reduction first (Generator.cs makeHotfixMethodInfoSimulation); used from milestone M7
    }

    // The one signature comparison of the generator (section 5.4): two methods
    // share a bridge when their keys are equal.
    //
    //     Key   := Ret "(" [Param {"," Param}] ")"
    //     Ret   := "void" | ["ref " | "ref readonly "] Type
    //     Param := Mode Type ["..."]               ; "..." marks a params array
    //     Mode  := "" | "ref " | "out " | "in "    ; "in" also covers C# 12 ref readonly
    //
    // Type is the name System.Type.ToString() gives the type at run time
    // (Names.Clr), so the legacy generator writes the same key from reflection
    // (Generator.cs bridgeKey) and Test/Native/surface_diff.py can compare the
    // bridge sets of both. Nullable annotations and tuple element names do not
    // appear in it, and dynamic is System.Object.
    internal static class SignatureKey
    {
        const int ValueTypeBoxing = 2;   // HotfixFlag.ValueTypeBoxing

        public static string Of(IMethodSymbol m)
        {
            return Of(m, KeyPurpose.DelegateBridge, 0);
        }

        // hotfixFlags: the HotfixFlag of the method's type (KeyPurpose.Hotfix only).
        public static string Of(IMethodSymbol m, KeyPurpose purpose, int hotfixFlags)
        {
            bool hotfix = purpose == KeyPurpose.Hotfix;
            bool boxing = hotfix && (hotfixFlags & ValueTypeBoxing) != 0;
            var sb = new StringBuilder();
            if (m.MethodKind == MethodKind.Constructor || m.ReturnsVoid)
            {
                sb.Append("void");
            }
            else
            {
                if (m.ReturnsByRefReadonly) sb.Append("ref readonly ");
                else if (m.ReturnsByRef) sb.Append("ref ");
                sb.Append(Names.Clr(m.ReturnType));
            }
            sb.Append('(');
            bool first = true;
            if (hotfix && !m.IsStatic)
            {
                // self comes first: the value type itself unless boxed, else object.
                sb.Append(IsValueType(m.ContainingType) && !boxing ? Names.Clr(m.ContainingType) : "System.Object");
                first = false;
            }
            foreach (var p in m.Parameters)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(Mode(p));
                // The hotfix reduction keeps by-ref, params and (unless boxed)
                // value-type parameters; the others become object.
                bool keep = !hotfix || p.RefKind != RefKind.None || p.IsParamsArray() || (IsValueType(p.Type) && !boxing);
                sb.Append(keep ? Names.Clr(p.Type) : "System.Object");
                if (p.IsParamsArray()) sb.Append("...");
            }
            return sb.Append(')').ToString();
        }

        public static string Mode(IParameterSymbol p)
        {
            if (p.RefKind == RefKind.Out) return "out ";
            if (MemberContext.IsInParam(p)) return "in ";
            if (p.RefKind == RefKind.Ref) return "ref ";
            return "";
        }

        // Type.IsValueType: false for a generic parameter, whatever its constraints.
        static bool IsValueType(ITypeSymbol t)
        {
            return t.TypeKind != TypeKind.TypeParameter && t.IsValueType;
        }
    }

    internal static partial class Wrappers
    {
        // ---- [CSharpCallLua]: which types get bridges ----

        static void CallLuaBridges(WrapperSet set, Compilation compilation, EquatableArray<ConfigEntry> entries,
            Dictionary<string, ITypeSymbol> typed, MemberContext ctx, List<string> notBound, List<string> structUses, CancellationToken ct)
        {
            var delegates = new List<INamedTypeSymbol>();
            var interfaces = new List<KeyValuePair<INamedTypeSymbol, List<ISymbol>>>();
            var seen = new HashSet<string>();
            foreach (var e in entries.Where(x => x.Kind == ConfigKind.CSharpCallLua && x.Problem == TypeProblem.None && x.LuaName != null)
                .OrderBy(x => x.Path ?? "", StringComparer.Ordinal).ThenBy(x => x.Span.Start))
            {
                ct.ThrowIfCancellationRequested();
                if (!seen.Add(e.LuaName)) continue;
                ITypeSymbol symbol;
                if (!typed.TryGetValue(e.LuaName, out symbol)) symbol = compilation.GetTypeByMetadataName(e.LuaName);
                var named = symbol as INamedTypeSymbol;
                if (named == null) continue;
                // An internal type too: its bridge is an internal class of the
                // same assembly (Config reports a type out of reach, XLSG002).
                if (Names.IsObsolete(named, ctx.ObsoleteErrorsOnly)) continue;
                string why = null;
                List<ISymbol> members = null;
                if (named.TypeKind == TypeKind.Delegate) why = DelegateProblem(named, ctx);
                else if (named.TypeKind == TypeKind.Interface) why = InterfaceMembers(named, ctx, out members);
                else continue; // XLSG006 reports it
                if (why != null)
                {
                    notBound.Add(e.LuaName + "|no bridge is generated: " + why);
                    continue;
                }
                ctx.Experimental.Add(named);
                ctx.Experimental.Add(named.DelegateInvokeMethod);
                if (named.TypeKind == TypeKind.Delegate) delegates.Add(named);
                else interfaces.Add(new KeyValuePair<INamedTypeSymbol, List<ISymbol>>(named, members));
            }
            structUses.AddRange(CallLuaStructUses(delegates, interfaces));
            DelegateBridges(set, delegates, ctx.Compilation);
            var models = interfaces.Select(kv => InterfaceModel(kv.Key, kv.Value, ctx.Compilation)).OrderBy(m => m.LuaName, StringComparer.Ordinal).ToList();
            set.Interfaces = new EquatableArray<TypeModel>(models.ToImmutableArray());
            var manifest = new Json().BeginArray();
            foreach (var m in models) manifest.Raw(m.Manifest);
            set.InterfaceManifest = manifest.EndArray().ToString();
        }

        // Why a delegate type cannot have a generated bridge, or null.
        static string DelegateProblem(INamedTypeSymbol type, MemberContext ctx)
        {
            var invoke = type.DelegateInvokeMethod;
            if (invoke == null) return "it has no Invoke method";
            return SignatureProblem(invoke, ctx);
        }

        static string SignatureProblem(IMethodSymbol m, MemberContext ctx)
        {
            // Generator.cs isRefReadOnlyUnusable(Type): Roslyn before 4.10 cannot
            // use these members at all (CS0570).
            if (ctx.RefReadOnlyUnusable(m)) return "'" + m.Name + "' has ref readonly parameters, which this C# compiler cannot use (CS0570)";
            if (m.ReturnsByRef || m.ReturnsByRefReadonly) return "'" + m.Name + "' returns by reference";
            string unbindable = MemberContext.Unbindable(m);
            if (unbindable != null) return "'" + m.Name + "': " + unbindable;
            if ((!m.ReturnsVoid && MemberContext.IsUnsupported(m.ReturnType)) || m.Parameters.Any(p => MemberContext.IsUnsupported(p.Type)))
                return "'" + m.Name + "' uses a pointer or ref struct, which cannot cross the bridge";
            return null;
        }

        // The members an interface bridge implements (Generator.cs getInterfaceInfo:
        // those of the interface and of every interface it extends), or why the
        // interface cannot be bridged. The legacy generator left out generic
        // methods and wrote a bridge that did not compile; here such an
        // interface gets no bridge.
        static string InterfaceMembers(INamedTypeSymbol type, MemberContext ctx, out List<ISymbol> members)
        {
            members = new List<ISymbol>();
            foreach (var itf in new[] { type }.Concat(type.AllInterfaces))
            {
                var signatures = new HashSet<string>();
                foreach (var member in itf.GetMembers())
                {
                    if (member.IsStatic)
                    {
                        if (member.IsAbstract) return "'" + member.Name + "' is a static abstract member";
                        continue;
                    }
                    // Only members a class implements: abstract ones and default
                    // implementations that can be overridden.
                    if (!(member.IsAbstract || member.IsVirtual)) continue;
                    if (member.DeclaredAccessibility != Accessibility.Public)
                    {
                        if (member.IsAbstract) return "'" + member.Name + "' is abstract and not public";
                        continue;
                    }
                    switch (member)
                    {
                        case IMethodSymbol m:
                            if (m.MethodKind != MethodKind.Ordinary) continue;
                            if (m.IsGenericMethod) return "'" + m.Name + "' is a generic method";
                            string why = SignatureProblem(m, ctx);
                            if (why != null) return why;
                            // Type arguments can make two methods one: F(T) and F(int) of I<int>.
                            string key = SignatureKey.Of(m);
                            if (!signatures.Add(m.Name + key.Substring(key.IndexOf('('))))
                                return "two methods '" + m.Name + "' take the same parameters, which C# cannot implement";
                            members.Add(m);
                            break;
                        case IPropertySymbol p:
                            if (p.IsIndexer && p.Parameters.Length != 1) return "an indexer with " + p.Parameters.Length + " parameters";
                            if (HasAccessor(p.SetMethod) && p.SetMethod.IsInitOnly) return "'" + p.Name + "' has an init-only setter";
                            if (p.ReturnsByRef || p.ReturnsByRefReadonly) return "'" + p.Name + "' returns by reference";
                            if (MemberContext.Unbindable(p) != null) return "'" + p.Name + "': " + MemberContext.Unbindable(p);
                            if (MemberContext.IsUnsupported(p.Type) || p.Parameters.Any(x => MemberContext.IsUnsupported(x.Type)))
                                return "'" + p.Name + "' uses a pointer or ref struct, which cannot cross the bridge";
                            if (ctx.RefReadOnlyUnusable(p.GetMethod) || ctx.RefReadOnlyUnusable(p.SetMethod))
                                return "'" + p.Name + "' has ref readonly parameters, which this C# compiler cannot use (CS0570)";
                            members.Add(p);
                            break;
                        case IEventSymbol ev:
                            members.Add(ev);
                            break;
                    }
                }
            }
            return null;
        }

        // ---- delegate bridges (LuaDelegateBridge.tpl.txt) ----

        static void DelegateBridges(WrapperSet set, List<INamedTypeSymbol> delegates, Compilation c)
        {
            var groups = new SortedDictionary<string, List<INamedTypeSymbol>>(StringComparer.Ordinal);
            foreach (var d in delegates)
            {
                string key = SignatureKey.Of(d.DelegateInvokeMethod);
                List<INamedTypeSymbol> list;
                if (!groups.TryGetValue(key, out list)) groups.Add(key, list = new List<INamedTypeSymbol>());
                list.Add(d);
            }
            var w = new Writer { Indent = 2 };
            var registration = new StringBuilder();
            var manifest = new Json().BeginArray();
            bool refReadOnly = false;
            int k = 0;
            foreach (var g in groups)
            {
                var list = g.Value.OrderBy(t => Names.Clr(t), StringComparer.Ordinal).ToList();
                string method = "__Gen_Delegate_Imp" + k++;
                DelegateBridge(w, method, list[0].DelegateInvokeMethod, c);
                manifest.BeginObject().Key("key").Value(g.Key).Key("delegates").BeginArray();
                foreach (var d in list)
                {
                    registration.Append("            b.Delegate(typeof(").Append(Names.Typeof(d)).Append("), __gen_bridge => new ")
                        .Append(Names.Cs(d)).Append("(__gen_bridge.").Append(method).Append("));\n");
                    manifest.Value(Names.Clr(d));
                    if (d.DelegateInvokeMethod.Parameters.Any(MemberContext.IsRefReadOnly)) refReadOnly = true;
                }
                manifest.EndArray().EndObject();
            }
            set.DelegateBridges = w.ToString();
            set.DelegateRegistration = registration.ToString();
            set.DelegateManifest = manifest.EndArray().ToString();
            // The bridges declare ref readonly parameters with `in`, which
            // compiles at every language version; C# 12 warns about the
            // delegate conversion (TemplateCommon RefReadOnlyPragma).
            set.DelegatePragmas = refReadOnly ? "#pragma warning disable CS9198 // `ref readonly` parameters bound to `in` bridges\n" : "";
        }

        // ---- [LuaCallCSharp] delegates: Lua calls them without reflection ----

        // The call of a delegate of each type, written as the wrapper of its
        // Invoke method: Lua passes the delegate as argument 1.
        static void DelegateCalls(WrapperSet set, List<INamedTypeSymbol> delegates, MemberContext ctx, List<string> notBound)
        {
            var c = ctx.Compilation;
            // An xLua without it calls them by reflection.
            if (delegates.Count == 0 || c.GetTypeByMetadataName("XLua.Binding.AssemblyBindings").GetMembers("DelegateCall").IsEmpty) return;
            var w = new Writer { Indent = 1 };
            var registration = new StringBuilder();
            int k = 0;
            foreach (var d in delegates.OrderBy(t => Names.Clr(t), StringComparer.Ordinal))
            {
                string why = DelegateProblem(d, ctx);
                if (why != null)
                {
                    notBound.Add(Names.Clr(d) + "|Lua calls it by reflection: " + why);
                    continue;
                }
                var invoke = d.DelegateInvokeMethod;
                ctx.Experimental.Add(d);
                ctx.Experimental.Add(invoke);
                var group = new MethodGroup { Key = "Call" + k++, Name = "Invoke" };
                foreach (int defaults in MemberContext.DefaultCounts(invoke))
                    group.Overloads.Add(new Overload { Method = invoke, DefaultCount = defaults, Parameters = invoke.Parameters.ToArray() });
                Method(w, new ClassInfo { Type = d }, group, ctx, "internal static");
                registration.Append("            b.DelegateCall(typeof(").Append(Names.Typeof(d)).Append("), DelegateCalls._m_").Append(group.Key).Append(");\n");
            }
            set.DelegateCalls = w.ToString();
            set.DelegateRegistration += registration.ToString();
        }

        // `in` for both `in` and `ref readonly`, as the legacy bridges declare them.
        static string BridgeModifier(IParameterSymbol p)
        {
            if (p.RefKind == RefKind.Out) return "out ";
            if (MemberContext.IsInParam(p)) return "in ";
            if (p.RefKind == RefKind.Ref) return "ref ";
            return "";
        }

        static bool IsResult(IParameterSymbol p)
        {
            return p.RefKind != RefKind.None && !MemberContext.IsInParam(p);
        }

        // TemplateCommon CallNeedTranslator(m, "") of a bridge: the return value or
        // a parameter needs the translator.
        static bool BridgeNeedsTranslator(IMethodSymbol m, Compilation c)
        {
            if (!m.ReturnsVoid && !JustLuaType(m.ReturnType, c)) return true;
            return m.Parameters.Any(p => p.IsParamsArray() || !JustLuaType(p.Type, c));
        }

        static void PushArgument(Writer w, IParameterSymbol p, string variable, bool isParams, Compilation c)
        {
            if (isParams)
            {
                var element = ((IArrayTypeSymbol)p.Type).ElementType;
                w.Line("if (" + variable + " != null) { for (int __gen_i = 0; __gen_i < " + variable + ".Length; ++__gen_i) "
                    + Push(element, variable + "[__gen_i]", c) + "; }");
            }
            else
            {
                w.Line(Push(p.Type, variable, c) + ";");
            }
        }

        static void LockOpen(Writer w, string target)
        {
            w.Line("#if THREAD_SAFE || HOTFIX_ENABLE");
            w.Line("lock (global::XLua.Binding.BindingApi.Lock(" + target + "))");
            w.Line("{");
            w.Line("#endif");
        }

        static void LockClose(Writer w)
        {
            w.Line("#if THREAD_SAFE || HOTFIX_ENABLE");
            w.Line("}");
            w.Line("#endif");
        }

        // A bridge's signature: the return type (null for void) and the
        // parameters after the DelegateBridge, as the delegate or the hotfix
        // reduction (SignatureKey, KeyPurpose.Hotfix) gives them.
        internal sealed class BridgeParam
        {
            public ITypeSymbol Type;
            public RefKind Kind;     // None, Ref, Out or In (in and ref readonly)
            public bool IsParams;
        }

        internal sealed class BridgeSignature
        {
            public ITypeSymbol Return;
            public List<BridgeParam> Parameters = new List<BridgeParam>();

            public static BridgeSignature Of(IMethodSymbol m)
            {
                var s = new BridgeSignature { Return = m.ReturnsVoid ? null : m.ReturnType };
                foreach (var p in m.Parameters)
                {
                    s.Parameters.Add(new BridgeParam { Type = p.Type, IsParams = p.IsParamsArray(),
                        Kind = p.RefKind == RefKind.Out ? RefKind.Out : MemberContext.IsInParam(p) ? RefKind.In : p.RefKind == RefKind.Ref ? RefKind.Ref : RefKind.None });
                }
                return s;
            }
        }

        // Around the pushes of a bridge's arguments: one that cannot be pushed (a
        // disposed LuaTable, a type Lua cannot hold) left the values below it on
        // the stack, which a game that catches the exception filled until the
        // process crashed. The pushes of numbers, bool and string cannot throw
        // and get no try.
        static bool OpenPushes(Writer w, IEnumerable<ITypeSymbol> types, Compilation c)
        {
            if (types.All(t => JustLuaType(t, c))) return false;
            w.Open("try");
            return true;
        }

        static void ClosePushes(Writer w, bool guarded, string top)
        {
            if (!guarded) return;
            w.Close().Open("catch");
            w.Line(LuaAPI + ".lua_settop(L, " + top + ");");
            w.Line("throw;");
            w.Close();
        }

        // How xlua_pcall_value reads a result (Conv) and the C# of its value and
        // whether it was valid, with the results and exceptions of FixCaster's readers.
        sealed class ScalarResult
        {
            public int Conv;
            public string Read;
        }

        static readonly Dictionary<string, ScalarResult> ScalarResults = new Dictionary<string, ScalarResult>
        {
            { "System.Int32", new ScalarResult { Conv = 1, Read = LuaAPI + ".int32Value({0}, {1})" } },
            { "System.UInt32", new ScalarResult { Conv = 1, Read = LuaAPI + ".uint32Value({0}, {1})" } },
            { "System.Int64", new ScalarResult { Conv = 1, Read = LuaAPI + ".int64Value({0}, {1})" } },
            { "System.UInt64", new ScalarResult { Conv = 1, Read = LuaAPI + ".uint64Value({0}, {1})" } },
            { "System.Double", new ScalarResult { Conv = 2, Read = "global::System.BitConverter.Int64BitsToDouble({0})" } },
            { "System.Single", new ScalarResult { Conv = 2, Read = "(float)global::System.BitConverter.Int64BitsToDouble({0})" } },
            { "System.Boolean", new ScalarResult { Conv = 3, Read = "{0} != 0" } },
        };

        // A BindingApi call that ends in `out valid`, and the return of its value
        // (scalar null: no result).
        static void ScalarCall(Writer w, string call, ScalarResult scalar)
        {
            w.Line("int __gen_valid;");
            w.Line((scalar != null ? "long __gen_value = " : "") + Api + call + ", out __gen_valid);");
            if (scalar != null) w.Line("return " + string.Format(scalar.Read, "__gen_value", "__gen_valid") + ";");
        }

        static void EndCall(Writer w, string bridge, string nargs, string errFunc, ScalarResult scalar)
        {
            ScalarCall(w, ".EndCall(" + bridge + ", L, " + nargs + ", " + errFunc + ", " + (scalar != null ? scalar.Conv : 0), scalar);
        }

        // An argument of xlua_call_values: its kind and its C#, or null for a type
        // that FixPush pushes in another way than as an int, a double or a bool.
        static Tuple<int, string> ScalarArg(ITypeSymbol t, string variable, Compilation c)
        {
            string push;
            if (!FixPush.TryGetValue(Full(t, c), out push)) return null;
            if (push == LuaAPI + ".xlua_pushinteger") return Tuple.Create(1, variable);
            if (push == LuaAPI + ".lua_pushnumber") return Tuple.Create(2, "global::System.BitConverter.DoubleToInt64Bits(" + variable + ")");
            return push == LuaAPI + ".lua_pushboolean" ? Tuple.Create(3, "(" + variable + " ? 1 : 0)") : null;
        }

        static void DelegateBridge(Writer w, string name, IMethodSymbol invoke, Compilation c)
        {
            DelegateBridge(w, name, BridgeSignature.Of(invoke), c);
        }

        static void DelegateBridge(Writer w, string name, BridgeSignature sig, Compilation c)
        {
            var ps = sig.Parameters;
            bool hasReturn = sig.Return != null;
            int inNum = ps.Count(p => p.Kind != RefKind.Out);
            Func<BridgeParam, bool> isResult = p => p.Kind == RefKind.Ref || p.Kind == RefKind.Out;
            int outNum = ps.Count(isResult) + (hasReturn ? 1 : 0);
            bool hasParams = ps.Count > 0 && ps[ps.Count - 1].IsParams;
            string last = "p" + (ps.Count - 1);
            var decl = new StringBuilder("internal static ").Append(hasReturn ? Names.Cs(sig.Return) : "void").Append(' ').Append(name)
                .Append("(this global::XLua.DelegateBridge __gen_bridge");
            for (int i = 0; i < ps.Count; i++)
            {
                string mode = ps[i].Kind == RefKind.Out ? "out " : ps[i].Kind == RefKind.In ? "in " : ps[i].Kind == RefKind.Ref ? "ref " : "";
                decl.Append(", ").Append(mode).Append(Names.Cs(ps[i].Type)).Append(" p").Append(i);
            }
            w.Line();
            w.Open(decl.Append(')').ToString());
            LockOpen(w, "__gen_bridge");
            w.Line("global::System.IntPtr L = global::XLua.Binding.BindingApi.State(__gen_bridge);");
            // Numbers and booleans travel with the native call (build/xlua.c
            // xlua_pcall_value): the result with lua_pcall and lua_settop, and up
            // to three arguments with the whole call.
            ScalarResult scalar = null;
            bool scalarReturn = !ps.Any(isResult) && (!hasReturn || ScalarResults.TryGetValue(Full(sig.Return, c), out scalar));
            var scalarArgs = ps.Select((p, i) => p.IsParams ? null : ScalarArg(p.Type, "p" + i, c)).ToList();
            if (scalarReturn && ps.Count <= 3 && scalarArgs.All(a => a != null))
            {
                int convs = hasReturn ? scalar.Conv : 0;
                for (int i = 0; i < ps.Count; i++) convs |= scalarArgs[i].Item1 << (4 * (i + 1));
                ScalarCall(w, ".CallValues(__gen_bridge, L, 0x" + convs.ToString("x")
                    + string.Concat(Enumerable.Range(0, 3).Select(i => ", " + (i < ps.Count ? scalarArgs[i].Item2 : "0"))), scalar);
                LockClose(w);
                w.Close();
                return;
            }
            // pcall_prepare pushes two values; more than BindingApi.UncheckedPushes need room first.
            if (hasParams)
            {
                w.Line("int __gen_push = " + (inNum + 1) + " + (" + last + " == null ? 0 : " + last + ".Length);");
                w.Line("if (__gen_push > global::XLua.Binding.BindingApi.UncheckedPushes) global::XLua.Binding.BindingApi.EnsureStack(L, __gen_push);");
            }
            else if (inNum + 2 > 10)
            {
                w.Line("global::XLua.Binding.BindingApi.EnsureStack(L, " + (inNum + 2) + ");");
            }
            w.Line("int errFunc = " + LuaAPI + ".pcall_prepare(L, global::XLua.Binding.BindingApi.ErrorFuncRef(__gen_bridge), global::XLua.Binding.BindingApi.Reference(__gen_bridge));");
            bool needsTranslator = (hasReturn && !JustLuaType(sig.Return, c)) || ps.Any(p => p.IsParams || !JustLuaType(p.Type, c));
            if (needsTranslator) w.Line("global::XLua.ObjectTranslator translator = global::XLua.Binding.BindingApi.Translator(__gen_bridge);");
            bool guarded = OpenPushes(w, ps.Where(p => p.Kind != RefKind.Out).Select(p => p.Type), c);
            for (int i = 0; i < ps.Count; i++)
            {
                if (ps[i].Kind == RefKind.Out) continue;
                string variable = "p" + i;
                if (hasParams && i == ps.Count - 1)
                {
                    var element = ((IArrayTypeSymbol)ps[i].Type).ElementType;
                    w.Line("if (" + variable + " != null) { for (int __gen_i = 0; __gen_i < " + variable + ".Length; ++__gen_i) "
                        + Push(element, variable + "[__gen_i]", c) + "; }");
                }
                else
                {
                    w.Line(Push(ps[i].Type, variable, c) + ";");
                }
            }
            ClosePushes(w, guarded, "errFunc - 1");
            string nargs = hasParams ? (inNum - 1) + " + (" + last + " == null ? 0 : " + last + ".Length)" : inNum.ToString();
            if (scalarReturn)
            {
                EndCall(w, "__gen_bridge", nargs, "errFunc", scalar);
                LockClose(w);
                w.Close();
                return;
            }
            w.Line("__gen_bridge.PCall(L, " + nargs + ", " + outNum + ", errFunc);");
            int outIdx = hasReturn ? 2 : 1;
            // As LuaDelegateBridge.tpl.txt: the results are read in try/finally,
            // so a conversion that throws (Lua's integer rule) restores the stack.
            if (outNum > 0) w.Open("try");
            for (int i = 0; i < ps.Count; i++)
            {
                if (!isResult(ps[i])) continue;
                w.Line(Cast(ps[i].Type, "errFunc + " + outIdx, "p" + i, false, false, c, true) + ";");
                outIdx++;
            }
            if (hasReturn) w.Line(Cast(sig.Return, "errFunc + 1", "__gen_ret", true, false, c, true) + ";");
            if (hasReturn) w.Line("return __gen_ret;");
            if (outNum > 0) w.Close().Open("finally");
            w.Line(LuaAPI + ".lua_settop(L, errFunc - 1);");
            if (outNum > 0) w.Close();
            LockClose(w);
            w.Close();
        }

        // ---- interface bridges (LuaInterfaceBridge.tpl.txt) ----

        public static string BridgeClassName(string luaName)
        {
            return "B" + ClassName(luaName).Substring(1);
        }

        static TypeModel InterfaceModel(INamedTypeSymbol type, List<ISymbol> members, Compilation c)
        {
            string luaName = Names.Clr(type);
            string className = BridgeClassName(luaName);
            var w = new Writer { Indent = 1 };
            bool refReadOnly = members.Any(m => (m is IMethodSymbol x && x.Parameters.Any(MemberContext.IsRefReadOnly))
                || (m is IPropertySymbol p && p.Parameters.Any(MemberContext.IsRefReadOnly)));
            // Explicit implementations declare ref readonly parameters with `in`
            // (TemplateCommon RefReadOnlyPragma).
            if (refReadOnly) w.Line("#pragma warning disable CS9196 // `ref readonly` parameters implemented with `in`");
            w.Line("// " + luaName);
            w.Open("internal sealed class " + className + " : global::XLua.LuaBase, " + Names.Cs(type));
            w.Open("internal static global::XLua.LuaBase __Create(int reference, global::XLua.LuaEnv luaenv)");
            w.Line("return new " + className + "(reference, luaenv);");
            w.Close();
            w.Line();
            w.Open("internal " + className + "(int reference, global::XLua.LuaEnv luaenv) : base(reference, luaenv)");
            w.Close();

            var methods = new List<string>();
            var properties = new List<string>();
            var events = new List<string>();
            var indexers = new List<string>();
            foreach (var member in members)
            {
                string owner = Names.Cs(member.ContainingType);
                switch (member)
                {
                    case IMethodSymbol m:
                        InterfaceMethod(w, owner + "." + Escape(m.Name), m.Name, m, null, c);
                        methods.Add(Signature(m, 0));
                        break;
                    case IPropertySymbol p when p.IsIndexer:
                        Indexer(w, owner, p, c);
                        indexers.Add(Names.Clr(p.ContainingType) + "::this[" + MemberContext.ParameterTypeName(p.Parameters[0]) + "]"
                            + (HasAccessor(p.GetMethod) ? " get" : "") + (HasAccessor(p.SetMethod) ? " set" : ""));
                        break;
                    case IPropertySymbol p:
                        Property(w, owner, p, c);
                        properties.Add(Names.Clr(p.ContainingType) + "::" + p.Name + (HasAccessor(p.GetMethod) ? " get" : "") + (HasAccessor(p.SetMethod) ? " set" : ""));
                        break;
                    case IEventSymbol e:
                        InterfaceEvent(w, owner, e, c);
                        events.Add(Names.Clr(e.ContainingType) + "::" + e.Name);
                        break;
                }
            }
            w.Close();

            var json = new Json().BeginObject().Key("type").Value(luaName);
            foreach (var list in new[] { new KeyValuePair<string, List<string>>("methods", methods), new KeyValuePair<string, List<string>>("properties", properties),
                new KeyValuePair<string, List<string>>("events", events), new KeyValuePair<string, List<string>>("indexers", indexers) })
            {
                json.Key(list.Key).BeginArray();
                foreach (var s in list.Value.OrderBy(x => x, StringComparer.Ordinal)) json.Value(s);
                json.EndArray();
            }
            json.EndObject();
            var experimental = new Experimental();
            foreach (var member in members.Concat(new[] { type })) experimental.Add(member);
            return new TypeModel
            {
                Pragmas = experimental.ToString(),
                LuaName = luaName,
                TypeofExpr = Names.Typeof(type),
                ClassName = className,
                Source = w.ToString(),
                Manifest = json.ToString(),
                Dropped = "",
            };
        }

        // The error function, the Lua table's function `luaName` and the table as self.
        static string PrepareMethod(string luaName)
        {
            return "int err_func = " + Api + ".PrepareMethod(this, L, " + Names.Literal(luaName) + ");";
        }

        // A call of the Lua table's function `luaName` with the table as self.
        // header: the declaration, or null inside an accessor (then names
        // gives the accessor's parameter names). An interface method checks
        // the stack for its arguments; accessors push few values.
        static void InterfaceMethod(Writer w, string header, string luaName, IMethodSymbol m, string[] names, Compilation c)
        {
            var ps = m.Parameters.ToArray();
            names = names ?? ps.Select((p, i) => "p" + i).ToArray();
            bool hasReturn = !m.ReturnsVoid;
            int inNum = CountIn(ps);
            int outNum = ps.Count(IsResult) + (hasReturn ? 1 : 0);
            bool hasParams = ps.Length > 0 && ps[ps.Length - 1].IsParamsArray();
            string last = ps.Length > 0 ? names[ps.Length - 1] : null;
            bool accessor = header == null;
            if (!accessor)
            {
                var decl = new StringBuilder(hasReturn ? Names.Cs(m.ReturnType) : "void").Append(' ').Append(header).Append('(');
                for (int i = 0; i < ps.Length; i++)
                {
                    if (i > 0) decl.Append(", ");
                    decl.Append(BridgeModifier(ps[i])).Append(Names.Cs(ps[i].Type)).Append(' ').Append(names[i]);
                }
                w.Line();
                w.Open(decl.Append(')').ToString());
            }
            LockOpen(w, "this");
            w.Line("global::System.IntPtr L = global::XLua.Binding.BindingApi.State(this);");
            if (!accessor)
            {
                // Up to four values besides the arguments.
                if (hasParams)
                {
                    w.Line("int __gen_push = " + (inNum + 3) + " + (" + last + " == null ? 0 : " + last + ".Length);");
                    w.Line("if (__gen_push > global::XLua.Binding.BindingApi.UncheckedPushes) global::XLua.Binding.BindingApi.EnsureStack(L, __gen_push);");
                }
                else if (inNum + 4 > 10)
                {
                    w.Line("global::XLua.Binding.BindingApi.EnsureStack(L, " + (inNum + 4) + ");");
                }
            }
            w.Line(PrepareMethod(luaName));
            ScalarResult scalar = null;
            bool scalarReturn = outNum == (hasReturn ? 1 : 0) && (!hasReturn || ScalarResults.TryGetValue(Full(m.ReturnType, c), out scalar));
            if (BridgeNeedsTranslator(m, c)) w.Line("global::XLua.ObjectTranslator translator = global::XLua.Binding.BindingApi.Translator(this);");
            bool guarded = OpenPushes(w, ps.Where(p => p.RefKind != RefKind.Out).Select(p => p.Type), c);
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].RefKind != RefKind.Out) PushArgument(w, ps[i], names[i], hasParams && i == ps.Length - 1, c);
            }
            ClosePushes(w, guarded, "err_func - 1");
            string nargs = hasParams ? inNum + " + (" + last + " == null ? 0 : " + last + ".Length)" : (inNum + 1).ToString();
            if (scalarReturn)
            {
                EndCall(w, "this", nargs, "err_func", scalar);
                LockClose(w);
                if (!accessor) w.Close();
                return;
            }
            w.Line("int __gen_error = " + LuaAPI + ".lua_pcall(L, " + nargs + ", " + outNum + ", err_func);");
            w.Line("if (__gen_error != 0) global::XLua.Binding.BindingApi.ThrowError(this, err_func - 1);");
            int outIdx = hasReturn ? 2 : 1;
            // As LuaInterfaceBridge.tpl.txt: the results are read in try/finally.
            if (outNum > 0) w.Open("try");
            for (int i = 0; i < ps.Length; i++)
            {
                if (!IsResult(ps[i])) continue;
                w.Line(Cast(ps[i].Type, "err_func + " + outIdx, names[i], false, false, c, true) + ";");
                outIdx++;
            }
            if (hasReturn) w.Line(Cast(m.ReturnType, "err_func + 1", "__gen_ret", true, false, c, true) + ";");
            if (hasReturn) w.Line("return __gen_ret;");
            if (outNum > 0) w.Close().Open("finally");
            w.Line(LuaAPI + ".lua_settop(L, err_func - 1);");
            if (outNum > 0) w.Close();
            LockClose(w);
            if (!accessor) w.Close();
        }

        // An accessor the bridge implements; a private one of a default
        // implementation is not part of the interface.
        static bool HasAccessor(IMethodSymbol accessor)
        {
            return accessor != null && (accessor.IsAbstract || accessor.IsVirtual);
        }

        static void Property(Writer w, string owner, IPropertySymbol p, Compilation c)
        {
            w.Line();
            w.Open(Names.Cs(p.Type) + " " + owner + "." + Escape(p.Name));
            if (HasAccessor(p.GetMethod))
            {
                w.Open("get");
                LockOpen(w, "this");
                w.Line("global::System.IntPtr L = global::XLua.Binding.BindingApi.State(this);");
                ScalarResult scalar;
                if (ScalarResults.TryGetValue(Full(p.Type, c), out scalar))
                {
                    ScalarCall(w, ".GetProperty(this, L, " + Names.Literal(p.Name) + ", " + scalar.Conv, scalar);
                }
                else
                {
                    if (!JustLuaType(p.Type, c)) w.Line("global::XLua.ObjectTranslator translator = global::XLua.Binding.BindingApi.Translator(this);");
                    w.Line("int oldTop = " + Api + ".GetProperty(this, L, " + Names.Literal(p.Name) + ");");
                    w.Open("try");
                    w.Line(Cast(p.Type, "-1", "__gen_ret", true, false, c, true) + ";");
                    w.Line("return __gen_ret;");
                    w.Close().Open("finally");
                    w.Line(LuaAPI + ".lua_settop(L, oldTop);");
                    w.Close();
                }
                LockClose(w);
                w.Close();
            }
            if (HasAccessor(p.SetMethod))
            {
                w.Open("set");
                LockOpen(w, "this");
                w.Line("global::System.IntPtr L = global::XLua.Binding.BindingApi.State(this);");
                var scalarValue = ScalarArg(p.Type, "value", c);
                if (scalarValue != null)
                {
                    w.Line(Api + ".SetProperty(this, L, " + Names.Literal(p.Name) + ", " + scalarValue.Item1 + ", " + scalarValue.Item2 + ");");
                    LockClose(w);
                    w.Close();
                    w.Close();
                    return;
                }
                if (!JustLuaType(p.Type, c))
                {
                    w.Line("int oldTop = " + LuaAPI + ".lua_gettop(L);"); // for ClosePushes
                    w.Line("global::XLua.ObjectTranslator translator = global::XLua.Binding.BindingApi.Translator(this);");
                }
                w.Line(LuaAPI + ".xlua_pushasciistring(L, " + Names.Literal(p.Name) + ");");
                bool guarded = OpenPushes(w, new[] { p.Type }, c);
                w.Line(Push(p.Type, "value", c) + ";");
                ClosePushes(w, guarded, "oldTop");
                w.Line(Api + ".SetProperty(this, L);");
                LockClose(w);
                w.Close();
            }
            w.Close();
        }

        static void Indexer(Writer w, string owner, IPropertySymbol p, Compilation c)
        {
            var key = p.Parameters[0];
            w.Line();
            w.Open(Names.Cs(p.Type) + " " + owner + ".this[" + BridgeModifier(key) + Names.Cs(key.Type) + " p0]");
            if (HasAccessor(p.GetMethod))
            {
                w.Open("get");
                InterfaceMethod(w, null, p.GetMethod.Name, p.GetMethod, new[] { "p0" }, c);
                w.Close();
            }
            if (HasAccessor(p.SetMethod))
            {
                w.Open("set");
                InterfaceMethod(w, null, p.SetMethod.Name, p.SetMethod, new[] { "p0", "value" }, c);
                w.Close();
            }
            w.Close();
        }

        static void InterfaceEvent(Writer w, string owner, IEventSymbol e, Compilation c)
        {
            w.Line();
            w.Open("event " + Names.Cs(e.Type) + " " + owner + "." + Escape(e.Name));
            foreach (var accessor in new[] { "add", "remove" })
            {
                w.Open(accessor);
                LockOpen(w, "this");
                w.Line("global::System.IntPtr L = global::XLua.Binding.BindingApi.State(this);");
                w.Line(PrepareMethod(accessor + "_" + e.Name));
                w.Line("global::XLua.ObjectTranslator translator = global::XLua.Binding.BindingApi.Translator(this);");
                bool guarded = OpenPushes(w, new ITypeSymbol[] { e.Type }, c);
                w.Line(Push(e.Type, "value", c) + ";");
                ClosePushes(w, guarded, "err_func - 1");
                EndCall(w, "this", "2", "err_func", null);
                LockClose(w);
                w.Close();
            }
            w.Close();
        }
    }
}
