// Class and enum wrappers (docs/design/source-generator.md, section 2 rows 1
// and 2, milestone M2). The C# is that of the legacy templates
// (Assets/XLua/Src/Editor/Template/LuaClassWrap.tpl.txt, LuaEnumWrap.tpl.txt
// and the helpers in TemplateCommon.lua.txt), written from the member model
// (Members.cs) in internal static classes of the assembly's generated
// namespace. Struct and enum values go through ObjectTranslator's general
// Push/Get/Update until GCOptimize pushers are generated (M4).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XLua.SourceGenerator
{
    // The output for one wrapped type. The text is rendered while the
    // symbols are at hand, so the model compares as strings (section 7).
    internal sealed class TypeModel : IEquatable<TypeModel>
    {
        public string LuaName;
        public string TypeofExpr;
        public string ClassName;     // the wrapper class, in the generated namespace
        public string Source;        // the wrapper file without its namespace header
        public string Manifest;      // the type's manifest entry (JSON)
        public string Dropped;       // "member: reason" lines, for XLSG004
        public string NoOps = "";       // "method|symbols" lines of [Conditional] methods that do nothing, for XLSG004
        public string Fallbacks = "";   // "member: reason" lines of members left to reflection, for XLSG004
        public string LinkXml = "";     // "assembly|type|element|name" lines: members reached by reflection (LinkXml.cs)
        public string ObfuzLines = "";  // the same lines for the obfuz rules (ObfuzRules.cs), and enums read by name
        public string Pragmas = "";     // the #pragma line for [Experimental] members, or "" (Experimental.cs)
        public string DelegateUses = "";  // "delegate CLR name|C# name|member" lines: the delegates that Lua gets from the members, the first member each (XLSG016)
        public string StructUses = "";  // "struct CLR name|member" lines: the structs the bound members pass, the first member each (XLSG014)

        public string HintName
        {
            get { return ClassName + ".g.cs"; }
        }

        public bool Equals(TypeModel o)
        {
            return o != null && LuaName == o.LuaName && TypeofExpr == o.TypeofExpr && ClassName == o.ClassName && Source == o.Source
                && Manifest == o.Manifest && Dropped == o.Dropped && NoOps == o.NoOps && Fallbacks == o.Fallbacks && LinkXml == o.LinkXml
                && ObfuzLines == o.ObfuzLines && Pragmas == o.Pragmas && StructUses == o.StructUses && DelegateUses == o.DelegateUses;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as TypeModel);
        }

        public override int GetHashCode()
        {
            return (LuaName ?? "").GetHashCode() ^ (Source ?? "").Length;
        }
    }

    // Everything the member model produced for an assembly.
    internal sealed class WrapperSet : IEquatable<WrapperSet>
    {
        public static readonly WrapperSet Empty = new WrapperSet
        {
            Types = EquatableArray<TypeModel>.Empty, Interfaces = EquatableArray<TypeModel>.Empty,
            ExtensionDelegates = "", ExtensionRegistration = "", ExtensionManifest = "[]",
        };

        public EquatableArray<TypeModel> Types;
        public EquatableArray<TypeModel> Interfaces;   // interface bridges (Bridges.cs), one file each
        public string ExtensionDelegates;      // delegate declarations for the extension method map
        public string ExtensionRegistration;   // b.ExtensionMethods(...) statements
        public string ExtensionManifest;       // JSON
        public string BoundElsewhere = "";     // "type|assembly" lines: wrapped by a referenced assembly (XLSG008)
        public string NotWrapped = "";         // "type|reason" lines: configured types without a wrapper or bridge (XLSG004)
        public string DelegateBridges = "";    // the members of the Bridges class (Bridges.cs)
        public string DelegatePragmas = "";    // #pragma lines the Bridges file needs
        public string Pragmas = "";            // the #pragma line for [Experimental] types and members in the files that are not one type's
        public string DelegateRegistration = "";   // b.Delegate(...) statements
        public string DelegateCalls = "";      // the members of the DelegateCalls class (Bridges.cs)
        public string DelegateManifest = "[]";     // JSON: the bridges by SignatureKey with their delegate types
        public string InterfaceManifest = "[]";    // JSON: the interface bridges with the members they implement
        public string StructsSource = "";      // the members of the Structs class (Structs.cs)
        public string PackSource = "";         // the members of the PackUnpack class
        public string StructRegistration = ""; // b.Struct, b.Caster and b.ArrayAccessor statements
        public string StructManifest = "[]";   // JSON: the GCOptimize types and their layout
        public string PackManifest = "[]";     // JSON: the types with Pack/UnPack
        public string NotPackable = "";        // "type|reason" lines: GCOptimize types that are not packed (XLSG010)
        public string SlowDelegates = "";      // "C# name|member" lines: [CSharpCallLua] delegates that Lua calls by reflection (XLSG016)
        public string BoxedStructs = "";       // the C# names, a line each: [LuaCallCSharp] structs that [GCOptimize] would pack (XLSG015)
        public string UnboundStructs = "";     // "type|C# name|fields" lines: GCOptimize structs Lua cannot read without reflection (XLSG014)
        public string ExposedStructs = "";     // "type|C# name|fields|member|assembly" lines: the same for a referenced assembly's struct that a bound member passes (XLSG014)
        public string LinkXml = "";            // the link.xml fragment (LinkXml.cs), or ""
        public string HotfixBridges = "";      // the members of the HotfixBridges class (HotfixBridges.cs), or ""
        public string HotfixManifest = "[]";   // JSON: the SignatureKey of every hotfix bridge
        public string ObfuzRules = "";         // the obfuz rule fragment (ObfuzRules.cs), or ""
        public string GcmMismatch = "";        // "define|runtime" when the GEN_CODE_MINIMIZE mode differs between this assembly and XLua (XLSG013)
        public bool Gcm;                       // the wrappers are GEN_CODE_MINIMIZE wrappers

        public bool Equals(WrapperSet o)
        {
            return o != null && Types.Equals(o.Types) && Interfaces.Equals(o.Interfaces) && ExtensionDelegates == o.ExtensionDelegates
                && ExtensionRegistration == o.ExtensionRegistration && ExtensionManifest == o.ExtensionManifest
                && BoundElsewhere == o.BoundElsewhere && NotWrapped == o.NotWrapped && DelegateBridges == o.DelegateBridges
                && DelegatePragmas == o.DelegatePragmas && Pragmas == o.Pragmas && DelegateRegistration == o.DelegateRegistration
                && DelegateCalls == o.DelegateCalls && DelegateManifest == o.DelegateManifest && InterfaceManifest == o.InterfaceManifest
                && StructsSource == o.StructsSource && PackSource == o.PackSource && StructRegistration == o.StructRegistration
                && StructManifest == o.StructManifest && PackManifest == o.PackManifest && NotPackable == o.NotPackable
                && SlowDelegates == o.SlowDelegates && BoxedStructs == o.BoxedStructs && UnboundStructs == o.UnboundStructs && ExposedStructs == o.ExposedStructs
                && LinkXml == o.LinkXml && HotfixBridges == o.HotfixBridges && HotfixManifest == o.HotfixManifest
                && ObfuzRules == o.ObfuzRules && GcmMismatch == o.GcmMismatch && Gcm == o.Gcm;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as WrapperSet);
        }

        public override int GetHashCode()
        {
            return Types.Length ^ ExtensionRegistration.Length;
        }
    }

    internal static partial class Wrappers
    {
        const string LuaAPI = "global::XLua.LuaDLL.Bridge";
        const string LuaTypes = "global::XLua.LuaTypes";
        const string Utils = "global::XLua.Utils";
        const string Translator = "global::XLua.ObjectTranslator";
        const string Callback = "[global::XLua.MonoPInvokeCallback(typeof(global::XLua.LuaDLL.lua_CSFunction))]";
        const string FindTranslator = "global::XLua.ObjectTranslator translator = global::XLua.ObjectTranslatorPool.Instance.Find(L);";
        // GEN_CODE_MINIMIZE (LuaClassWrapGCM.tpl.txt): a member is a private
        // extension method of the translator, bound as a CSharpWrapper delegate
        // closed over it. Lua calls the native trampoline
        // (xlua_push_csharp_wrapper), whose single C# entry
        // (StaticLuaCallbacks.CSharpWrapperCallerImpl) finds the translator,
        // passes lua_gettop and catches exceptions. Private, so that the
        // _m_<name> of one wrapper class is not a candidate in another's
        // registration (CS0121).
        const string GcmParameters = "(this " + Translator + " translator, global::System.IntPtr L, int gen_param_count)";

        // ---- the configuration ----

        public static WrapperSet Build(Compilation compilation, EquatableArray<ConfigEntry> entries, System.Threading.CancellationToken ct)
        {
            if (compilation.GetTypeByMetadataName("XLua.Binding.BindingApi") == null) return WrapperSet.Empty;
            var ctx = new MemberContext
            {
                Compilation = compilation,
                ObsoleteErrorsOnly = Names.ObsoleteErrorsOnly(compilation),
                OldCompiler = typeof(Compilation).Assembly.GetName().Version < new Version(4, 10),
                StringType = compilation.GetSpecialType(SpecialType.System_String),
                Gcm = RuntimeIsGcm(compilation),
            };
            bool gcmDefined = GcmDefined(compilation);
            foreach (var e in entries)
            {
                if (e.Kind == ConfigKind.BlackList && e.Member != null && e.LuaName != null)
                {
                    ctx.BlackList.Add(new BlackListRule { Type = e.LuaName, Member = e.Member, Parameters = e.Parameters == null ? null : e.Parameters.Split('|') });
                }
                else if (e.Kind == ConfigKind.DoNotGen && e.LuaName != null && !string.IsNullOrEmpty(e.Names))
                {
                    HashSet<string> set;
                    if (!ctx.DoNotGen.TryGetValue(e.LuaName, out set)) ctx.DoNotGen.Add(e.LuaName, set = new HashSet<string>());
                    set.UnionWith(e.Names.Split('|'));
                }
            }

            // The [LuaCallCSharp] types in the order the configuration lists
            // them (the order of extension classes breaks overload ties, as the
            // legacy generator's list order does).
            var typed = TypedConfiguration(compilation);
            var luaCallCSharp = new List<INamedTypeSymbol>();
            var delegateCalls = new List<INamedTypeSymbol>();
            var notWrapped = new List<string>();
            var seen = new HashSet<string>();
            foreach (var e in entries.Where(x => x.Kind == ConfigKind.LuaCallCSharp && x.Problem == TypeProblem.None && x.LuaName != null)
                .OrderBy(x => x.Path ?? "", StringComparer.Ordinal).ThenBy(x => x.Span.Start))
            {
                if (!seen.Add(e.LuaName)) continue;
                ITypeSymbol symbol;
                if (!typed.TryGetValue(e.LuaName, out symbol)) symbol = compilation.GetTypeByMetadataName(e.LuaName);
                var named = symbol as INamedTypeSymbol;
                if (named == null)
                {
                    // The legacy generator wraps array types with the members
                    // reflection reports for them (Get, Set, Address), which
                    // Roslyn does not model; they use reflection here.
                    if (symbol is IArrayTypeSymbol) notWrapped.Add(e.LuaName + "|array types are not wrapped yet; Lua reaches them through reflection");
                    continue;
                }
                // Generator.cs GetGenConfig: public, not obsolete, not a delegate, no compiler-generated name.
                if (!Names.IsPublic(named) || Names.IsObsolete(named, ctx.ObsoleteErrorsOnly) || named.MetadataName.Contains("<")) continue;
                if (named.TypeKind == TypeKind.Delegate)
                {
                    delegateCalls.Add(named);
                    continue;
                }
                if (MemberContext.IsUnsupported(named))
                {
                    notWrapped.Add(e.LuaName + "|a ref struct, which cannot cross the bridge; Lua does not see its members");
                    continue;
                }
                if (MemberContext.IsUIntPtr(named))
                {
                    notWrapped.Add(e.LuaName + "|xLua does not convert nuint; use nint or ulong");
                    continue;
                }
                luaCallCSharp.Add(named);
            }
            foreach (var t in luaCallCSharp)
            {
                ctx.Wrapped.Add(Names.Clr(t));
                if (MemberContext.PublicStaticMethods(t).Any(m => m.IsExtensionMethod)) ctx.ExtensionClasses.Add(t);
            }
            // What the member model reads from the configuration and the compiler.
            var fingerprint = new StringBuilder();
            fingerprint.Append(ctx.ObsoleteErrorsOnly).Append(ctx.OldCompiler).Append(XLuaBindingGenerator.ApiVersion).Append(ctx.Gcm ? "|gcm" : "");
            foreach (var r in ctx.BlackList) fingerprint.Append('|').Append(r.Type).Append(':').Append(r.Member).Append(':').Append(r.Parameters == null ? "-" : string.Join(",", r.Parameters));
            foreach (var kv in ctx.DoNotGen.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                fingerprint.Append('|').Append(kv.Key).Append('=').Append(string.Join(",", kv.Value.OrderBy(x => x, StringComparer.Ordinal)));
            fingerprint.Append('|').Append((int)((CSharpCompilation)compilation).LanguageVersion).Append('|')
                .Append(string.Join(",", ((compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions)?.PreprocessorSymbolNames ?? new string[0]).OrderBy(x => x, StringComparer.Ordinal)));
            // The GCOptimize types decide how wrappers push and read values (M4).
            var built = BuildStructs(compilation, entries, typed, luaCallCSharp, ctx);
            var structs = structSets.GetValue(compilation, _ => built); // the same for the same compilation
            fingerprint.Append(structs.Fingerprint);
            ctx.Fingerprint = fingerprint.ToString();

            // Types a referenced assembly already wraps (its [assembly:
            // GeneratedBindings] list, section 5.1) keep that wrapper. They
            // still count as wrapped for the member model and the map.
            var elsewhere = BoundByReferences(compilation);
            // Not in xLua's own assembly (an asmdef in Unity): its UnityEngine defaults
            // (GenAttributes.cs) are not the project's configuration, and nothing there
            // could bind them.
            bool runtimeItself = SymbolEqualityComparer.Default.Equals(
                compilation.GetTypeByMetadataName("XLua.Binding.BindingApi").ContainingAssembly, compilation.Assembly);
            bool strictMinimal = NoReflectionDefined(compilation) && !runtimeItself;
            var models = new List<TypeModel>();
            var skipped = new List<string>();
            foreach (var t in luaCallCSharp)
            {
                ct.ThrowIfCancellationRequested();
                string other;
                if (elsewhere.TryGetValue(Names.Clr(t), out other))
                {
                    skipped.Add(Names.Clr(t) + "|" + other);
                    continue;
                }
                models.Add(ModelOf(t, ctx, compilation));
            }
            var set2 = new WrapperSet
            {
                Types = new EquatableArray<TypeModel>(models.OrderBy(m => m.LuaName, StringComparer.Ordinal).ToImmutableArray()),
                BoundElsewhere = string.Join("\n", skipped.OrderBy(x => x, StringComparer.Ordinal)),
                NotWrapped = string.Join("\n", notWrapped.OrderBy(x => x, StringComparer.Ordinal)),
                Gcm = ctx.Gcm,
                GcmMismatch = gcmDefined != ctx.Gcm ? (gcmDefined ? "on" : "off") + "|" + (ctx.Gcm ? "with" : "without") : "",
            };
            ctx.Experimental = new Experimental();
            ExtensionMap(set2, compilation, entries, typed, luaCallCSharp, ctx, elsewhere);
            var callLuaUses = new List<string>();
            CallLuaBridges(set2, compilation, entries, typed, ctx, notWrapped, callLuaUses, ct);
            DelegateCalls(set2, delegateCalls, ctx, notWrapped);
            var bridged = new HashSet<string>(entries.Where(x => x.Kind == ConfigKind.CSharpCallLua && x.LuaName != null).Select(x => x.LuaName));
            var called = new HashSet<string>(delegateCalls.Select(d => Names.Clr(d)));
            set2.SlowDelegates = string.Join("\n", models.SelectMany(m => m.DelegateUses.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                .Select(line => line.Split('|')).Where(x => bridged.Contains(x[0]) && !called.Contains(x[0])).GroupBy(x => x[0])
                .Select(g => g.Select(x => x[1] + "|" + x[2]).OrderBy(x => x, StringComparer.Ordinal).First()).OrderBy(x => x, StringComparer.Ordinal));
            // XLSG014: before the struct set is trimmed to what the wrappers
            // use (a Nullable<T> or an array element is pushed boxed).
            var unbound = strictMinimal ? UnboundStructs(structs, ctx, elsewhere, callLuaUses) : new List<string>();
            var exposed = strictMinimal ? ExposedStructs(structs, ctx, elsewhere, models, callLuaUses) : new List<string>();
            HotfixBridges(set2, compilation, entries, ctx, notWrapped);
            set2.NotWrapped = string.Join("\n", notWrapped.OrderBy(x => x, StringComparer.Ordinal));
            var trimmed = structs.Copy();
            TrimStructs(trimmed, string.Concat(set2.Types.Select(t => t.Source)) + string.Concat(set2.Interfaces.Select(t => t.Source))
                + set2.DelegateBridges + set2.DelegateCalls, compilation);
            structs = trimmed;
            foreach (var s in structs.Values.Concat(structs.Tables).Concat(structs.Packed))
            {
                ctx.Experimental.Add(s.Type);
                foreach (var f in s.Type.GetMembers().Where(f => f is IFieldSymbol || f is IPropertySymbol)) ctx.Experimental.Add(f);
            }
            foreach (var t in typed.Values) ctx.Experimental.Add(t);
            ctx.Experimental.Add(models.Concat(set2.Interfaces).Select(m => m.Pragmas));
            set2.Pragmas = ctx.Experimental.ToString();
            set2.StructsSource = StructsSource(structs, compilation);
            set2.PackSource = PackSource(structs, compilation);
            set2.StructRegistration = StructRegistration(structs);
            set2.StructManifest = StructManifest(structs);
            set2.PackManifest = PackManifest(structs);
            set2.NotPackable = string.Join("\n", structs.NotPackable);
            // A struct a reference binds is that assembly's to mark, and its warning.
            if (!runtimeItself)
                set2.BoxedStructs = string.Join("\n", structs.Boxed.Where(x => !elsewhere.ContainsKey(x.Substring(0, x.IndexOf('|'))))
                    .Select(x => x.Substring(x.IndexOf('|') + 1)).OrderBy(x => x, StringComparer.Ordinal));
            set2.UnboundStructs = string.Join("\n", unbound);
            set2.ExposedStructs = string.Join("\n", exposed);
            var reflectionUse = ReflectionUseLinkLines(compilation, entries, typed);
            var inherited = InheritedLinkLines(compilation, luaCallCSharp);
            set2.LinkXml = LinkXmlDocument(set2.Types.SelectMany(t => t.LinkXml.Split('\n')).Concat(reflectionUse)
                .Concat(BoundTypeLinkLines(compilation, luaCallCSharp, LinkAll)).Concat(inherited));
            set2.ObfuzRules = ObfuzRulesDocument(set2.Types.SelectMany(t => t.ObfuzLines.Split('\n')).Concat(reflectionUse)
                .Concat(BoundTypeLinkLines(compilation, luaCallCSharp, KeepName)).Concat(inherited));
            return set2;
        }

        // ---- GEN_CODE_MINIMIZE ----

        // The mode follows the define (Player Settings scripting defines or
        // csc.rsp), as the legacy generator's GCM templates do. The minimal
        // preset implies it unless XLUA_NO_GCM is defined: the rule of the
        // <xlua-preset> blocks that Tools/presets.py writes into xLua's files
        // (#if XLUA_PRESET_MINIMAL / #if !XLUA_NO_GCM / #define
        // GEN_CODE_MINIMIZE), so that this assembly and xLua agree.
        internal static bool GcmDefined(Compilation compilation)
        {
            foreach (var tree in compilation.SyntaxTrees)
            {
                if (tree.Options is CSharpParseOptions o) return GcmDefined(o.PreprocessorSymbolNames);
            }
            return false;
        }

        internal static bool GcmDefined(IEnumerable<string> symbols)
        {
            var set = new HashSet<string>(symbols);
            return set.Contains("GEN_CODE_MINIMIZE") || (set.Contains("XLUA_PRESET_MINIMAL") && !set.Contains("XLUA_NO_GCM"));
        }

        // ---- XLUA_NO_REFLECTION ----

        // Strict minimal: XLUA_NO_REFLECTION, which XLUA_PRESET_MINIMAL implies
        // unless XLUA_REFLECTION is defined (the rule of the <xlua-preset>
        // blocks, as in GcmDefined). xLua then reaches no member of a type
        // without generated bindings.
        internal static bool NoReflectionDefined(Compilation compilation)
        {
            foreach (var tree in compilation.SyntaxTrees)
            {
                if (tree.Options is CSharpParseOptions o) return NoReflectionDefined(o.PreprocessorSymbolNames);
            }
            return false;
        }

        internal static bool NoReflectionDefined(IEnumerable<string> symbols)
        {
            var set = new HashSet<string>(symbols);
            return set.Contains("XLUA_NO_REFLECTION") || (set.Contains("XLUA_PRESET_MINIMAL") && !set.Contains("XLUA_REFLECTION"));
        }

        // XLSG014 (owner decision 2026-10-28): [GCOptimize] gives a struct its
        // pusher and reader, not a wrapper, so without reflection Lua cannot
        // read or set its fields unless the struct is also [LuaCallCSharp], here
        // or in a referenced assembly with generated bindings. A packable
        // PackAsTable struct is pushed as a Lua table, whose fields need no
        // wrapper. Only the structs this assembly configures: a referenced
        // assembly reports its own. Reported whether or not anything passes the
        // struct; since owner decision Q58 of 2026-10-28 the warning names the
        // first [CSharpCallLua] delegate or interface that passes it, if any
        // (callLuaUses, CallLuaStructUses), as the last part of the line.
        static List<string> UnboundStructs(StructSet structs, MemberContext ctx, Dictionary<string, string> elsewhere, List<string> callLuaUses)
        {
            var users = FirstUsers(callLuaUses);
            return structs.Values.Concat(structs.Tables)
                .Where(s => s.Own && !s.IsEnum && s.Type.IsValueType && (s.Fields.Count > 0 || s.Bytes) && !(s.Flag == 1 && s.Size != -1)
                    && !ctx.Wrapped.Contains(s.Clr) && !elsewhere.ContainsKey(s.Clr))
                .Select(s =>
                {
                    string user;
                    return s.Clr + "|" + s.Type.ToDisplayString() + "|" + FieldNames(s)
                        + "|" + (users.TryGetValue(s.Clr, out user) ? user : "");
                })
                .Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        static string FieldNames(StructType s)
        {
            return s.Fields.Count > 0 ? string.Join(", ", s.Fields.Select(f => f.Name)) : "which are properties";
        }

        // "CLR name|user" lines as a map, the first line of each struct.
        static Dictionary<string, string> FirstUsers(IEnumerable<string> lines)
        {
            var users = new Dictionary<string, string>();
            foreach (var line in lines)
            {
                int bar = line.IndexOf('|');
                string clr = line.Substring(0, bar);
                if (!users.ContainsKey(clr)) users.Add(clr, line.Substring(bar + 1));
            }
            return users;
        }

        // XLSG014 for the structs a referenced assembly configures (owner
        // decision Q41 of 2026-10-28), such as xLua's UnityEngine defaults in
        // GenAttributes.cs: this assembly pushes them without boxing, but
        // without reflection Lua reads their fields only through a wrapper.
        // Reported only where a member this assembly binds passes one between
        // Lua and C# (its parameters, result, property or field type), naming
        // the first such member: a project that never exposes Vector3 hears
        // nothing about it. Since owner decision Q58 of 2026-10-28 also where a
        // [CSharpCallLua] delegate or interface of this assembly passes one
        // (callLuaUses), named when no bound member passes it.
        static List<string> ExposedStructs(StructSet structs, MemberContext ctx, Dictionary<string, string> elsewhere, List<TypeModel> models,
            List<string> callLuaUses)
        {
            var candidates = new Dictionary<string, StructType>();
            foreach (var s in structs.Values.Concat(structs.Tables))
            {
                if (!s.Own && !s.IsEnum && s.Type.IsValueType && (s.Fields.Count > 0 || s.Bytes) && !(s.Flag == 1 && s.Size != -1)
                    && !ctx.Wrapped.Contains(s.Clr) && !elsewhere.ContainsKey(s.Clr) && !candidates.ContainsKey(s.Clr))
                {
                    candidates.Add(s.Clr, s);
                }
            }
            var first = new Dictionary<string, string>();
            if (candidates.Count == 0) return new List<string>();
            foreach (var m in models.OrderBy(m => m.LuaName, StringComparer.Ordinal))
            {
                foreach (var line in m.StructUses.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = line.Split('|');
                    if (candidates.ContainsKey(parts[0]) && !first.ContainsKey(parts[0])) first.Add(parts[0], "'" + parts[1] + "'");
                }
            }
            foreach (var kv in FirstUsers(callLuaUses))
            {
                if (candidates.ContainsKey(kv.Key) && !first.ContainsKey(kv.Key)) first.Add(kv.Key, kv.Value);
            }
            return first.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv =>
            {
                var s = candidates[kv.Key];
                return s.Clr + "|" + s.Type.ToDisplayString() + "|" + FieldNames(s) + "|" + kv.Value
                    + "|" + (s.Type.ContainingAssembly == null ? "" : s.Type.ContainingAssembly.Name);
            }).ToList();
        }

        // The struct types (not primitives, enums, decimal or Nullable<T>, but
        // the T of a Nullable<T> or an array) that the bound members of a type
        // pass between Lua and C#, with the first member that does, as
        // "CLR name|C# member" lines (XLSG014, Q41).
        static string StructUses(INamedTypeSymbol type, ClassInfo info)
        {
            var first = new Dictionary<string, string>();
            string owner = type.ToDisplayString();
            Action<ITypeSymbol, string> use = (t, member) => UseStruct(first, t, owner + "." + member);
            Action<IMethodSymbol, IEnumerable<IParameterSymbol>, string> method = (m, parameters, member) =>
            {
                use(m.ReturnType, member);
                foreach (var p in parameters) use(p.Type, member);
            };
            foreach (var o in info.Constructors) method(o.Method, o.Parameters, "ctor");
            foreach (var g in info.Methods) foreach (var o in g.Overloads) method(o.Method, o.Parameters, g.Name);
            foreach (var g in info.Operators) foreach (var o in g.Overloads) method(o, o.Parameters, g.Name);
            foreach (var a in info.Getters) use(a.Type, a.Name);
            foreach (var a in info.Setters) use(a.Type, a.Name);
            foreach (var i in info.Indexers) method(i, i.Parameters, "this[]");
            foreach (var i in info.NewIndexers) method(i, i.Parameters, "this[]");
            return string.Join("\n", first.Select(kv => kv.Key + "|" + kv.Value));
        }

        // The delegates that Lua gets from the bound members of a type, and so can
        // call: results, properties, fields and out parameters. A plain parameter
        // is a function that Lua gives.
        static string DelegateUses(INamedTypeSymbol type, ClassInfo info)
        {
            var first = new Dictionary<string, string>();
            Action<ITypeSymbol, string> use = (t, member) =>
            {
                if (t == null || t.TypeKind != TypeKind.Delegate || first.ContainsKey(Names.Clr(t))) return;
                first.Add(Names.Clr(t), t.ToDisplayString() + "|" + type.ToDisplayString() + "." + member);
            };
            foreach (var g in info.Methods)
            {
                foreach (var o in g.Overloads)
                {
                    use(o.Method.ReturnType, g.Name);
                    foreach (var p in o.Parameters.Where(p => p.RefKind == RefKind.Out || p.RefKind == RefKind.Ref)) use(p.Type, g.Name);
                }
            }
            foreach (var a in info.Getters) use(a.Type, a.Name);
            foreach (var i in info.Indexers) use(i.ReturnType, "this[]");
            return string.Join("\n", first.Select(kv => kv.Key + "|" + kv.Value));
        }

        // Records user as the first that passes t, when t is a struct (not a
        // primitive, enum, decimal or Nullable<T>; the T of a Nullable<T> or an
        // array) that first does not have yet (XLSG014).
        static void UseStruct(Dictionary<string, string> first, ITypeSymbol t, string user)
        {
            while (t is IArrayTypeSymbol array) t = array.ElementType;
            if (t is INamedTypeSymbol n && n.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T) t = n.TypeArguments[0];
            if (t == null || t.TypeKind != TypeKind.Struct || MemberContext.IsPrimitive(t) || t.SpecialType == SpecialType.System_Decimal) return;
            string clr = Names.Clr(t);
            if (!first.ContainsKey(clr)) first.Add(clr, user);
        }

        // XLSG014 for [CSharpCallLua] delegates and interfaces (owner decision
        // Q58 of 2026-10-28): the structs that the bridged delegates (Invoke's
        // parameters and result) and interfaces (their methods' parameters and
        // results, their properties' and indexers' types) pass between Lua and
        // C#, as "CLR name|user" lines, the first user each, delegates and
        // interfaces in name order. user is the phrase the warning prints.
        static List<string> CallLuaStructUses(List<INamedTypeSymbol> delegates, List<KeyValuePair<INamedTypeSymbol, List<ISymbol>>> interfaces)
        {
            var first = new Dictionary<string, string>();
            foreach (var d in delegates.OrderBy(d => d.ToDisplayString(), StringComparer.Ordinal))
            {
                var invoke = d.DelegateInvokeMethod;
                string user = "the [CSharpCallLua] delegate '" + d.ToDisplayString() + "'";
                if (!invoke.ReturnsVoid) UseStruct(first, invoke.ReturnType, user);
                foreach (var p in invoke.Parameters) UseStruct(first, p.Type, user);
            }
            foreach (var kv in interfaces.OrderBy(kv => kv.Key.ToDisplayString(), StringComparer.Ordinal))
            {
                foreach (var member in kv.Value)
                {
                    string user = "the [CSharpCallLua] interface member '" + kv.Key.ToDisplayString() + "."
                        + (member is IPropertySymbol ip && ip.IsIndexer ? "this[]" : member.Name) + "'";
                    if (member is IMethodSymbol m)
                    {
                        if (!m.ReturnsVoid) UseStruct(first, m.ReturnType, user);
                        foreach (var p in m.Parameters) UseStruct(first, p.Type, user);
                    }
                    else if (member is IPropertySymbol prop)
                    {
                        UseStruct(first, prop.Type, user);
                        foreach (var p in prop.Parameters) UseStruct(first, p.Type, user);
                    }
                }
            }
            return first.Select(kv => kv.Key + "|" + kv.Value).ToList();
        }

        // XLua compiled with GEN_CODE_MINIMIZE declares XLua.CSharpWrapper, and
        // its Utils.RegisterFunc and the class register helpers take it instead
        // of lua_CSFunction. The wrappers follow XLua when the define of this
        // assembly differs (XLSG013): only XLua's mode compiles and runs.
        internal static bool RuntimeIsGcm(Compilation compilation)
        {
            var wrapper = compilation.GetTypeByMetadataName("XLua.CSharpWrapper");
            return wrapper != null && wrapper.TypeKind == TypeKind.Delegate;
        }

        // ---- the cache of models of types from metadata (section 7) ----

        // Types from referenced assemblies (UnityEngine, the BCL, packages) do
        // not change between edits of the assembly being compiled, but their
        // models are rebuilt on every compilation: about 2 ms per type
        // (build/SOURCEGEN.md). The cache keeps them, keyed by the module
        // version id of the type's assembly, the type, the configuration the
        // member model reads and the extension methods that apply to the type
        // (those can come from source). Unity's compiler server keeps the
        // generator loaded, so the cache outlives one compilation.
        static readonly Dictionary<string, TypeModel> cache = new Dictionary<string, TypeModel>();
        static readonly object cacheLock = new object();
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, HashSet<string>> referencedNames
            = new System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, HashSet<string>>();
        const int CacheLimit = 20000;

        internal static int CacheHits;   // for the timing probe

        internal static void ClearCache()
        {
            lock (cacheLock) cache.Clear();
        }

        static TypeModel ModelOf(INamedTypeSymbol t, MemberContext ctx, Compilation compilation)
        {
            string key = CacheKey(t, ctx, compilation);
            TypeModel model;
            if (key != null)
            {
                lock (cacheLock)
                {
                    if (cache.TryGetValue(key, out model))
                    {
                        CacheHits++;
                        return model;
                    }
                }
            }
            ctx.Experimental = new Experimental();
            ctx.Experimental.Add(t);
            model = t.TypeKind == TypeKind.Enum ? EnumModel(t, ctx) : ClassModel(t, ctx);
            model.Pragmas = ctx.Experimental.ToString();
            if (key != null)
            {
                lock (cacheLock)
                {
                    if (cache.Count >= CacheLimit) cache.Clear();
                    cache[key] = model;
                }
            }
            return model;
        }

        static string CacheKey(INamedTypeSymbol t, MemberContext ctx, Compilation compilation)
        {
            // Type arguments may come from other assemblies; only cache types
            // whose whole chain is in one metadata assembly.
            var assembly = t.ContainingAssembly;
            if (assembly == null || SymbolEqualityComparer.Default.Equals(assembly, compilation.Assembly)) return null;
            // The base classes add overloads (MemberContext.InheritedOverloads).
            var bases = new List<Guid>();
            for (var b = t.BaseType; b != null; b = b.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(b.ContainingAssembly, assembly)) continue;
                Guid? id = ModuleId(compilation, b.ContainingAssembly);
                if (id == null) return null;
                bases.Add(id.Value);
            }
            for (var c = t; c != null; c = c.ContainingType)
            {
                if (c.TypeArguments.Any(a => !SymbolEqualityComparer.Default.Equals(a.ContainingAssembly, assembly) && a.SpecialType == SpecialType.None)) return null;
            }
            Guid? mvid = ModuleId(compilation, assembly);
            if (mvid == null) return null;
            var sb = new StringBuilder();
            foreach (var id in bases) sb.Append(id).Append('|');
            sb.Append(mvid.Value).Append('|').Append(Names.Clr(t)).Append('|').Append(ctx.Fingerprint).Append('|');
            // The assemblies the type's assembly references that this
            // compilation does not: their types are error types here, so the
            // same DLL gives another model in an assembly that references them
            // (a struct parameter read as an object, for example).
            var referenced = referencedNames.GetValue(compilation, c => new HashSet<string>(c.ReferencedAssemblyNames.Select(a => a.Name)));
            foreach (var module in assembly.Modules)
            {
                foreach (var name in module.ReferencedAssemblies.Select(a => a.Name).Where(n => !referenced.Contains(n)).OrderBy(n => n, StringComparer.Ordinal))
                    sb.Append('-').Append(name);
            }
            sb.Append('|');
            if (t.TypeKind != TypeKind.Interface)
            {
                foreach (var m in ctx.ExtensionMethodsOf(t))
                {
                    sb.Append(Signature(m, 0)).Append(m.ReturnType.ToDisplayString()).Append(';');
                }
            }
            return sb.ToString();
        }

        // The module version id of a referenced DLL, or null.
        static Guid? ModuleId(Compilation compilation, IAssemblySymbol assembly)
        {
            var reference = assembly == null ? null : compilation.GetMetadataReference(assembly) as PortableExecutableReference;
            if (reference == null) return null;
            try
            {
                return (reference.GetMetadata() as AssemblyMetadata)?.GetModules()[0].GetModuleVersionId();
            }
            catch (Exception)
            {
                return null;
            }
        }

        // The types that referenced assemblies wrap, by Lua name, with the assembly's name.
        static Dictionary<string, string> BoundByReferences(Compilation compilation)
        {
            var result = new Dictionary<string, string>();
            foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                foreach (var a in assembly.GetAttributes())
                {
                    if (a.AttributeClass == null || a.AttributeClass.ToDisplayString() != "XLua.Binding.GeneratedBindingsAttribute") continue;
                    if (a.ConstructorArguments.Length < 3 || a.ConstructorArguments[2].Kind != TypedConstantKind.Array) continue;
                    foreach (var v in a.ConstructorArguments[2].Values)
                    {
                        if (v.Value is ITypeSymbol t && !result.ContainsKey(Names.Clr(t))) result.Add(Names.Clr(t), assembly.Name);
                    }
                }
            }
            return result;
        }

        // The types of [assembly: X(typeof(T), ...)] and [assembly: X(typeof(A), typeof(B)...)] by Lua name.
        static Dictionary<string, ITypeSymbol> TypedConfiguration(Compilation compilation)
        {
            var result = new Dictionary<string, ITypeSymbol>();
            foreach (var a in compilation.Assembly.GetAttributes())
            {
                if (a.AttributeClass == null || a.AttributeClass.ContainingNamespace == null || a.AttributeClass.ContainingNamespace.ToDisplayString() != "XLua") continue;
                var kind = Config.KindOf(a);
                IEnumerable<ITypeSymbol> types = kind.HasValue && Config.TakesTypes(kind.Value) ? Config.ConfiguredTypes(a)
                    : a.ConstructorArguments.Length > 0 && a.ConstructorArguments[0].Kind == TypedConstantKind.Type && a.ConstructorArguments[0].Value is ITypeSymbol t
                        ? new[] { t } : Enumerable.Empty<ITypeSymbol>();
                foreach (var type in types)
                {
                    string name = Names.Clr(type);
                    if (!result.ContainsKey(name)) result.Add(name, type);
                }
            }
            return result;
        }

        // Generator.cs GenLuaRegister: the extension methods Lua finds through
        // the map (InternalGlobals.extensionMethodMap): those of ReflectionUse
        // classes, and those of [LuaCallCSharp] classes for types without a
        // wrapper of this assembly, or named in DoNotGen (the lazy member of the wrapper finds
        // them there).
        static void ExtensionMap(WrapperSet set, Compilation compilation, EquatableArray<ConfigEntry> entries, Dictionary<string, ITypeSymbol> typed,
            List<INamedTypeSymbol> luaCallCSharp, MemberContext ctx, Dictionary<string, string> elsewhere)
        {
            var reflectionUse = new List<INamedTypeSymbol>();
            var seen = new HashSet<string>();
            foreach (var e in entries.Where(x => x.Kind == ConfigKind.ReflectionUse && x.Problem == TypeProblem.None && x.LuaName != null)
                .OrderBy(x => x.Path ?? "", StringComparer.Ordinal).ThenBy(x => x.Span.Start))
            {
                if (!seen.Add(e.LuaName)) continue;
                ITypeSymbol symbol;
                if (!typed.TryGetValue(e.LuaName, out symbol)) symbol = compilation.GetTypeByMetadataName(e.LuaName);
                if (symbol is INamedTypeSymbol n && !Names.IsObsolete(n, ctx.ObsoleteErrorsOnly)) reflectionUse.Add(n);
            }

            var methods = new List<IMethodSymbol>();
            foreach (var t in reflectionUse.Where(t => t.MightContainExtensionMethods))
            {
                methods.AddRange(Closed(MemberContext.PublicStaticMethods(t).Where(m => m.IsExtensionMethod && !ctx.IsObsolete(m) && MemberContext.CanCrossBridge(m)), ctx));
            }
            foreach (var t in luaCallCSharp.Where(t => t.MightContainExtensionMethods))
            {
                foreach (var m in Closed(MemberContext.PublicStaticMethods(t).Where(m => m.IsExtensionMethod && !ctx.IsObsolete(m) && MemberContext.CanCrossBridge(m)), ctx))
                {
                    var extended = m.Parameters[0].Type;
                    // A wrapper from a referenced assembly does not have this
                    // assembly's extension methods.
                    if (!ctx.Wrapped.Contains(Names.Clr(extended)) || elsewhere.ContainsKey(Names.Clr(extended)) || (ctx.IsDoNotGen(extended, m.Name) && !ctx.IsMethodBlackListed(m.OriginalDefinition)))
                    {
                        methods.Add(m);
                    }
                }
            }

            var delegates = new StringBuilder();
            var registration = new StringBuilder();
            var manifest = new Json();
            manifest.BeginArray();
            var byType = new List<KeyValuePair<ITypeSymbol, List<int>>>();
            for (int i = 0; i < methods.Count; i++)
            {
                var m = methods[i];
                delegates.Append("        delegate ").Append(m.ReturnsByRefReadonly ? "ref readonly " : m.ReturnsByRef ? "ref " : "").Append(Names.Cs(m.ReturnType)).Append(" __GEN_DELEGATE").Append(i).Append('(')
                    .Append(string.Join(", ", m.Parameters.Select(p => Modifier(p) + Names.Cs(p.Type) + " p" + p.Ordinal))).Append(");\n");
                var extended = m.Parameters[0].Type;
                var slot = byType.FirstOrDefault(kv => SymbolEqualityComparer.Default.Equals(kv.Key, extended));
                if (slot.Key == null)
                {
                    slot = new KeyValuePair<ITypeSymbol, List<int>>(extended, new List<int>());
                    byType.Add(slot);
                }
                slot.Value.Add(i);
            }
            foreach (var kv in byType)
            {
                registration.Append("            b.ExtensionMethods(typeof(").Append(Names.Cs(kv.Key)).Append("), new global::System.Reflection.MethodInfo[] {\n");
                foreach (int i in kv.Value)
                {
                    var m = methods[i];
                    registration.Append("                new __GEN_DELEGATE").Append(i).Append('(').Append(Names.Cs(m.ContainingType)).Append('.')
                        .Append(Escape(m.Name)).Append(").Method,\n");
                    manifest.Value(Names.Clr(kv.Key) + " <- " + Signature(m.OriginalDefinition, 0));
                }
                registration.Append("            });\n");
            }
            manifest.EndArray();
            // __GEN_DELEGATE declares a `ref readonly` parameter with `ref`, what
            // Roslyn before 4.10 sees; Roslyn 4.10 (Unity 6000.6) warns CS9198 on
            // the conversion. As the legacy template (TemplateCommon RefReadOnlyPragma),
            // disable it only where such a parameter occurs.
            if (methods.Any(m => m.Parameters.Any(MemberContext.IsRefReadOnly)))
            {
                delegates.Insert(0, "#pragma warning disable CS9198 // `ref readonly` parameters declared with `ref`\n");
            }
            set.ExtensionDelegates = delegates.ToString();
            set.ExtensionRegistration = registration.ToString();
            set.ExtensionManifest = manifest.ToString();
        }

        // Generator.cs makeGenericMethodIfNeeded: a generic method closed over
        // the most derived constraint of each type parameter.
        static IEnumerable<IMethodSymbol> Closed(IEnumerable<IMethodSymbol> methods, MemberContext ctx)
        {
            foreach (var m in methods)
            {
                if (!m.IsGenericMethod)
                {
                    yield return m;
                    continue;
                }
                if (!ctx.IsSupportedGenericMethod(m)) continue;
                yield return m.Construct(m.TypeParameters.Select(ctx.StandIn).ToArray());
            }
        }

        // ---- names ----

        // The wrapper class: the Lua name with every character that is not a
        // letter, digit or '_' replaced, and a hash of the Lua name, so that
        // A.B_C and A_B.C get different classes.
        public static string ClassName(string luaName)
        {
            var sb = new StringBuilder("W_");
            foreach (char c in luaName) sb.Append(c < 128 && (char.IsLetterOrDigit(c) || c == '_') ? c : '_');
            uint hash = 2166136261;
            foreach (byte b in Encoding.UTF8.GetBytes(luaName)) hash = unchecked((hash ^ b) * 16777619);
            return sb.Append('_').Append(hash.ToString("x8")).ToString();
        }

        // A member name as C# code: @name for keywords (TemplateCommon UnK).
        static string Escape(string name)
        {
            return SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;
        }

        // The name of a type in error messages (TemplateCommon CsFullTypeName without global::).
        static string Display(ITypeSymbol t)
        {
            return t.ToDisplayString();
        }

        static string Local(IParameterSymbol p)
        {
            return "_" + (string.IsNullOrEmpty(p.Name) ? "arg" + p.Ordinal : p.Name);
        }

        static string Modifier(IParameterSymbol p)
        {
            switch (p.RefKind)
            {
                case RefKind.Out: return "out ";
                case RefKind.Ref: return "ref ";
                case RefKind.In: return "in "; // written at the call too: F(x) prefers F(int) to F(in int)
                default: return (int)p.RefKind == 4 ? "ref " : ""; // ref readonly, passed with ref
            }
        }

        // ---- types (TemplateCommon) ----

        // A method's type parameter stands for its class constraint
        // (TemplateCommon _CsFullTypeName of a generic parameter: its BaseType).
        static ITypeSymbol Effective(ITypeSymbol t, Compilation c)
        {
            if (t is ITypeParameterSymbol p)
            {
                var cls = p.ConstraintTypes.FirstOrDefault(x => x.TypeKind == TypeKind.Class);
                return cls ?? t;
            }
            if (t is IDynamicTypeSymbol) return c.ObjectType; // Names.Cs
            if (t is IArrayTypeSymbol a)
            {
                var element = Effective(a.ElementType, c);
                return SymbolEqualityComparer.Default.Equals(element, a.ElementType) ? t : c.CreateArrayTypeSymbol(element, a.Rank);
            }
            return t;
        }

        static string Cs(ITypeSymbol t, Compilation c)
        {
            return Names.Cs(Effective(t, c));
        }

        // TemplateCommon getSafeFullName: the type's FullName.
        static string Full(ITypeSymbol t, Compilation c)
        {
            return Names.Clr(Effective(t, c));
        }

        static bool IsStruct(ITypeSymbol t, Compilation c)
        {
            t = Effective(t, c);
            return t.IsValueType && !MemberContext.IsPrimitive(t);
        }

        // ObjectCasters.IsStrictArg: a struct or enum that Lua must pass as one.
        // An argument of such a type without a generated reader is read with
        // BindingApi.GetStructArg, which raises for nil (and, for a struct, a
        // number) as the emitted and reflection wrappers do (the generated
        // readers of GCOptimize types and [LuaCallCSharp] enums raise the same,
        // Structs.cs). Enums since owner decision Q34 of 2026-10-28.
        internal static bool IsStrictArg(ITypeSymbol t)
        {
            return IsStrictStruct(t) || (t.TypeKind == TypeKind.Enum && t.IsValueType);
        }

        // ObjectCasters.IsStrictStruct: a struct other than a primitive, an
        // enum, decimal or Nullable<T>.
        internal static bool IsStrictStruct(ITypeSymbol t)
        {
            return t.IsValueType && !MemberContext.IsPrimitive(t) && t.TypeKind != TypeKind.Enum
                && t.SpecialType != SpecialType.System_Decimal && t.SpecialType != SpecialType.System_IntPtr
                && t.SpecialType != SpecialType.System_UIntPtr
                && (t.OriginalDefinition == null || t.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T);
        }

        // A Nullable<S> of a strict struct S (ObjectCasters.IsStrictResult
        // without S itself).
        internal static bool IsNullableStrictStruct(ITypeSymbol t)
        {
            return t is INamedTypeSymbol n && n.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
                && IsStrictStruct(n.TypeArguments[0]);
        }

        static bool NeedUpdate(ITypeSymbol t, Compilation c)
        {
            t = Effective(t, c);
            return t.IsValueType && !MemberContext.IsPrimitive(t) && t.TypeKind != TypeKind.Enum && t.SpecialType != SpecialType.System_Decimal;
        }

        static bool IsDelegate(ITypeSymbol t)
        {
            return t.TypeKind == TypeKind.Delegate || t.SpecialType == SpecialType.System_Delegate || t.SpecialType == SpecialType.System_MulticastDelegate;
        }

        static readonly Dictionary<string, string> FixChecker = new Dictionary<string, string>
        {
            { "System.Boolean", LuaTypes + ".LUA_TBOOLEAN == " + LuaAPI + ".lua_type" },
            { "System.Byte", LuaAPI + ".xlua_isinteger_number" },
            { "System.Char", LuaAPI + ".xlua_isinteger_number" },
            { "System.Double", LuaTypes + ".LUA_TNUMBER == " + LuaAPI + ".lua_type" },
            { "System.Int16", LuaAPI + ".xlua_isinteger_number" },
            { "System.Int32", LuaAPI + ".xlua_isinteger_number" },
            { "System.SByte", LuaAPI + ".xlua_isinteger_number" },
            { "System.Single", LuaTypes + ".LUA_TNUMBER == " + LuaAPI + ".lua_type" },
            { "System.UInt16", LuaAPI + ".xlua_isinteger_number" },
            { "System.UInt32", LuaAPI + ".xlua_isinteger_number" },
            { "System.IntPtr", LuaTypes + ".LUA_TLIGHTUSERDATA == " + LuaAPI + ".lua_type" },
        };

        // TemplateCommon integerArgCaster: Lua's integer rule (LuaDLL.cs) for
        // arguments, whose error names the argument; results use the xlua_get*
        // readers in FixCaster.
        static readonly Dictionary<string, string> IntegerArgCaster = new Dictionary<string, string>
        {
            { "System.Byte", LuaAPI + ".xlua_checkbyte" },
            { "System.Char", LuaAPI + ".xlua_checkchar" },
            { "System.Int16", LuaAPI + ".xlua_checkint16" },
            { "System.Int32", LuaAPI + ".xlua_checkint32" },
            { "System.Int64", LuaAPI + ".xlua_checkinteger" },
            { "System.SByte", LuaAPI + ".xlua_checksbyte" },
            { "System.UInt16", LuaAPI + ".xlua_checkuint16" },
            { "System.UInt32", LuaAPI + ".xlua_checkuint32" },
            { "System.UInt64", LuaAPI + ".xlua_checkuint64" },
        };

        static readonly Dictionary<string, string> TypedCaster = new Dictionary<string, string>
        {
            { "System.Single", LuaAPI + ".lua_tonumber" },
        };

        static readonly Dictionary<string, string> FixCaster = new Dictionary<string, string>
        {
            { "System.Double", LuaAPI + ".lua_tonumber" },
            { "System.String", LuaAPI + ".lua_tostring" },
            { "System.Boolean", LuaAPI + ".lua_toboolean" },
            { "System.Byte[]", LuaAPI + ".lua_tobytes" },
            { "System.IntPtr", LuaAPI + ".lua_touserdata" },
            { "System.Byte", LuaAPI + ".xlua_getbyte" },
            { "System.Char", LuaAPI + ".xlua_getchar" },
            { "System.Int16", LuaAPI + ".xlua_getint16" },
            { "System.SByte", LuaAPI + ".xlua_getsbyte" },
            { "System.UInt16", LuaAPI + ".xlua_getuint16" },
            { "System.UInt32", LuaAPI + ".xlua_getuint32" },
            { "System.UInt64", LuaAPI + ".xlua_getuint64" },
            { "System.Int32", LuaAPI + ".xlua_getint32" },
            { "System.Int64", LuaAPI + ".xlua_getinteger" },
        };

        static readonly Dictionary<string, string> FixPush = new Dictionary<string, string>
        {
            { "System.Byte", LuaAPI + ".xlua_pushinteger" },
            { "System.Char", LuaAPI + ".xlua_pushinteger" },
            { "System.Int16", LuaAPI + ".xlua_pushinteger" },
            { "System.Int32", LuaAPI + ".xlua_pushinteger" },
            { "System.Int64", LuaAPI + ".lua_pushint64" },
            { "System.SByte", LuaAPI + ".xlua_pushinteger" },
            { "System.Single", LuaAPI + ".lua_pushnumber" },
            { "System.UInt16", LuaAPI + ".xlua_pushinteger" },
            { "System.UInt32", LuaAPI + ".xlua_pushuint" },
            { "System.UInt64", LuaAPI + ".lua_pushuint64" },
            { "System.Double", LuaAPI + ".lua_pushnumber" },
            { "System.String", LuaAPI + ".lua_pushstring" },
            { "System.Byte[]", LuaAPI + ".lua_pushstring" },
            { "System.Boolean", LuaAPI + ".lua_pushboolean" },
            { "System.IntPtr", LuaAPI + ".lua_pushlightuserdata" },
            { "System.Decimal", "translator.PushDecimal" },
            { "System.Object", "translator.PushAny" },
        };

        static readonly HashSet<string> NoTranslator = new HashSet<string>
        {
            "System.Byte", "System.Char", "System.Int16", "System.Int32", "System.Int64", "System.SByte", "System.Single", "System.UInt16",
            "System.UInt32", "System.UInt64", "System.Double", "System.String", "System.Boolean", "System.Void", "System.IntPtr", "System.Byte[]",
        };

        static string Check(ITypeSymbol t, int idx, bool isParams, Compilation c)
        {
            string start = isParams ? "(" + LuaTypes + ".LUA_TNONE == " + LuaAPI + ".lua_type(L, " + idx + ") || " : "";
            string end = isParams ? ")" : "";
            string name = Full(t, c);
            string i = idx.ToString();
            string body;
            // translator.Assignable<object> in one call: true for every value
            // unless a checker was registered for object.
            if (name == "System.Object")
                body = "global::XLua.Binding.BindingApi.ObjectCheck(translator, L, " + i + ")";
            else if (name == "System.String" || name == "System.Byte[]")
                body = "(" + LuaAPI + ".lua_isnil(L, " + i + ") || " + LuaAPI + ".lua_type(L, " + i + ") == " + LuaTypes + ".LUA_TSTRING)";
            else if (name == "System.Int64")
                body = "(" + LuaAPI + ".xlua_isinteger_number(L, " + i + ") || " + LuaAPI + ".lua_isint64(L, " + i + "))";
            else if (name == "System.UInt64")
                body = "(" + LuaAPI + ".xlua_isinteger_number(L, " + i + ") || " + LuaAPI + ".lua_isuint64(L, " + i + "))";
            else if (name == "System.Decimal")
                body = "(" + LuaTypes + ".LUA_TNUMBER == " + LuaAPI + ".lua_type(L, " + i + ") || translator.IsDecimal(L, " + i + "))";
            else if (name == "XLua.LuaTable")
                body = "(" + LuaAPI + ".lua_isnil(L, " + i + ") || " + LuaAPI + ".lua_type(L, " + i + ") == " + LuaTypes + ".LUA_TTABLE)";
            else if (name == "XLua.LuaFunction")
                body = "(" + LuaAPI + ".lua_isnil(L, " + i + ") || " + LuaAPI + ".lua_type(L, " + i + ") == " + LuaTypes + ".LUA_TFUNCTION)";
            else
            {
                string checker;
                body = (FixChecker.TryGetValue(name, out checker) ? checker : "translator.Assignable<" + Cs(t, c) + ">") + "(L, " + i + ")";
            }
            return start + body + end;
        }

        // TemplateCommon GetCasterStatement (lua_result false: an argument).
        static string Cast(ITypeSymbol t, int idx, string variable, bool declare, bool isParams, Compilation c)
        {
            return Cast(t, idx.ToString(), variable, declare, isParams, c, false);
        }

        // luaResult: a value C# reads back from Lua (a delegate or interface
        // bridge's return value or out/ref result), not an argument: integers
        // use the xlua_get* readers (TemplateCommon GetResultCasterStatement).
        static string Cast(ITypeSymbol t, string idx, string variable, bool declare, bool isParams, Compilation c, bool luaResult)
        {
            string name = Full(t, c);
            bool isStruct = IsStruct(t, c);
            string statement = "";
            if (declare)
            {
                statement = Cs(t, c) + " " + variable + (isStruct && !TypedCaster.ContainsKey(name) && !FixCaster.ContainsKey(name) ? ";" : " = ");
            }
            else if (!isStruct)
            {
                statement = variable + " = ";
            }
            string i = idx;
            string caster;
            if (isParams)
                return statement + "translator.GetParams<" + Cs(((IArrayTypeSymbol)Effective(t, c)).ElementType, c) + ">(L, " + i + ")";
            if (!luaResult && IntegerArgCaster.TryGetValue(name, out caster))
                return statement + caster + "(L, " + i + ")";
            if (TypedCaster.TryGetValue(name, out caster))
                return statement + "(" + Cs(t, c) + ")" + caster + "(L, " + i + ")";
            if (IsDelegate(Effective(t, c)))
                return statement + "translator.GetDelegate<" + Cs(t, c) + ">(L, " + i + ")";
            if (FixCaster.TryGetValue(name, out caster))
                return statement + caster + "(L, " + i + ")";
            // BindingApi.GetObject<object>: GetObject without the typeof lookup (below).
            if (name == "System.Object")
                return statement + "global::XLua.Binding.BindingApi.GetObject<object>(translator, L, " + i + ")";
            if (isStruct && !luaResult && IsStrictArg(Effective(t, c)) && StructsOf(c).GetterOf(Effective(t, c)) == null)
                return statement + "global::XLua.Binding.BindingApi.GetStructArg(translator, L, " + i + ", out " + variable + ")";
            // A Nullable<S> argument of a strict struct S: BindingApi.GetNullableStructArg,
            // as the emitted and reflection wrappers read it: null for nil or
            // nothing, StructExpected for a value that is no S (owner decision
            // Q62 of 2026-10-28; it was GetObject, which gave null for it).
            // translator.Get reads values C# reads back (Q59).
            if (isStruct && !luaResult && IsNullableStrictStruct(Effective(t, c)))
                return statement + "global::XLua.Binding.BindingApi.GetNullableStructArg(translator, L, " + i + ", out " + variable + ")";
            if (isStruct)
                return statement + StructGet(Effective(t, c), i, variable, c, luaResult);
            // A class, interface or array type: BindingApi.GetObject<T>, which is
            // (T)translator.GetObject(L, i, typeof(T)) without the typeof for a C#
            // object (IL2CPP looks each Type object up under a lock), and
            // GetUnityObjectArg<T> the same way. A value type that gets here (a
            // primitive without a reader, such as UIntPtr) keeps GetObject.
            if (!luaResult && RefusesTables(Effective(t, c)))
                return statement + "global::XLua.Binding.BindingApi.GetUnityObjectArg<" + Cs(t, c) + ">(translator, L, " + i + ")";
            if (!Effective(t, c).IsReferenceType)
                return statement + "(" + Cs(t, c) + ")translator.GetObject(L, " + i + ", typeof(" + Cs(t, c) + "))";
            return statement + "global::XLua.Binding.BindingApi.GetObject<" + Cs(t, c) + ">(translator, L, " + i + ")";
        }

        // ObjectCasters.RefusesTables: a Lua table never converts to
        // UnityEngine.Object or a class derived from it
        // (https://github.com/Tencent/xLua/issues/918). Found by name, as at run time.
        internal static bool RefusesTables(ITypeSymbol t)
        {
            if (t == null || t.TypeKind != TypeKind.Class) return false;
            for (ITypeSymbol b = t; b != null; b = b.BaseType)
            {
                if (b.ToDisplayString() == "UnityEngine.Object") return true;
            }
            return false;
        }

        // TemplateCommon StructGetName: the generated reader of a GCOptimize
        // type or [LuaCallCSharp] enum (Structs.cs), else ObjectTranslator.Get<T>.
        // luaResult: a value C# reads back from Lua, for which the reader gives
        // default(T) where Lua has no value instead of raising (owner decision
        // Q35 of 2026-10-28).
        static string StructGet(ITypeSymbol t, string idx, string variable, Compilation c, bool luaResult = false)
        {
            var s = StructsOf(c).GetterOf(t);
            return s != null ? "Structs.Get_" + s.Id + "(translator, L, " + idx + ", out " + variable + (luaResult ? ", true)" : ")")
                : "translator.Get(L, " + idx + ", out " + variable + ")";
        }

        static string Push(ITypeSymbol t, string variable, Compilation c)
        {
            var e = Effective(t, c);
            if (t is IDynamicTypeSymbol) variable = "(object)(" + variable + ")"; // Names.Cs
            string push;
            if (FixPush.TryGetValue(Names.Clr(e), out push)) return push + "(L, " + variable + ")";
            // TemplateCommon genPushAndUpdateTypes: without boxing (Structs.cs).
            var s = StructsOf(c).PushedType(e);
            if (s != null) return "Structs.Push_" + s.Id + "(translator, L, " + variable + ")";
            // Interfaces, ValueType and Enum: the value can be a struct or an enum.
            if (e.TypeKind == TypeKind.Interface || e.SpecialType == SpecialType.System_ValueType || e.SpecialType == SpecialType.System_Enum || (e.OriginalDefinition != null && e.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T))
                return "translator.PushAny(L, " + variable + ")";
            // A struct known here: what translator.Push(object) does for it,
            // without looking up the boxed value's Type (BindingApi.PushStruct).
            // Enums keep Push, which caches their userdata, and so does a struct
            // that converts to LuaBase or LuaCSFunction: C# picks that overload.
            if (e.TypeKind == TypeKind.Struct && IsStrictStruct(e) && !ConvertsTo(e, "XLua.LuaBase", c)
                && !ConvertsTo(e, "XLua.LuaDLL.lua_CSFunction", c))
                return "global::XLua.Binding.BindingApi.PushStruct(translator, L, " + variable + ")";
            return "translator.Push(L, " + variable + ")";
        }

        static bool ConvertsTo(ITypeSymbol t, string metadataName, Compilation c)
        {
            var target = c.GetTypeByMetadataName(metadataName);
            return target != null && c.HasImplicitConversion(t, target);
        }

        static string Update(ITypeSymbol t, int idx, string variable, Compilation c)
        {
            var s = StructsOf(c).PushedType(Effective(t, c));
            if (s != null) return "Structs.Update_" + s.Id + "(translator, L, " + idx + ", " + variable + ")";
            return "translator.Update(L, " + idx + ", " + variable + ")";
        }

        static string Self(ITypeSymbol type, Compilation c)
        {
            string cs = Names.Cs(type);
            if (IsStruct(type, c)) return cs + " gen_to_be_invoked;" + (IsStrictArg(type) && StructsOf(c).GetterOf(type) == null
                ? "global::XLua.Binding.BindingApi.GetStructArg(translator, L, 1, out gen_to_be_invoked)" : StructGet(type, "1", "gen_to_be_invoked", c));
            if (type.SpecialType == SpecialType.System_Object) return "object gen_to_be_invoked = global::XLua.Binding.BindingApi.FastGetCSObj(translator, L, 1)";
            return cs + " gen_to_be_invoked = (" + cs + ")global::XLua.Binding.BindingApi.FastGetCSObj(translator, L, 1)";
        }

        // The translator and self of an instance member. A class's object comes with
        // the state the translator is found by, in one native call; the GCM entry
        // passes the translator, and a struct is read from the Lua stack.
        static void FindTranslatorAndSelf(Writer w, INamedTypeSymbol type, Compilation c)
        {
            if (w.Gcm || IsStruct(type, c))
            {
                FindTranslatorLine(w);
                w.Line(Self(type, c) + ";");
                return;
            }
            w.Line("global::XLua.ObjectTranslator translator;");
            w.Line(Self(type, c).Replace("FastGetCSObj(translator, L, 1)", "GetSelf(L, out translator)") + ";");
        }

        // The same with the arguments in that native call, when they are one to
        // three numbers or booleans; for a static function two or three arguments
        // alone. Returns the C# that reads each argument, or null with nothing
        // written: any other argument needs calls of its own, which take the value
        // from the Lua stack.
        static List<string> SelfAndValues(Writer w, INamedTypeSymbol type, bool isStatic, List<ITypeSymbol> args, Compilation c)
        {
            if (args.Count > 3 || args.Count < (isStatic ? 2 : 1) || (!isStatic && IsStruct(type, c))) return null;
            int first = isStatic ? 1 : 2, convs = 0;
            var reads = new List<string>();
            for (int i = 0; i < args.Count; i++)
            {
                string name = Full(args[i], c), checker, value = "gen_value" + i;
                int conv = IntegerArgCaster.TryGetValue(name, out checker) ? 1 : name == "System.Double" || name == "System.Single" ? 2 : name == "System.Boolean" ? 3 : 0;
                if (conv == 0) return null;
                convs |= conv << (4 * (i + 1));
                reads.Add(conv == 3 ? value + " != 0"
                    : conv == 2 ? (name == "System.Single" ? "(float)" : "") + "global::System.BitConverter.Int64BitsToDouble(" + value + ")"
                    : "(gen_valid & " + (1 << i) + ") != 0 ? unchecked((" + Cs(args[i], c) + ")" + value + ") : " + checker + "(L, " + (first + i) + ")");
            }
            w.Line("long gen_value0, gen_value1, gen_value2;");
            w.Line("int gen_valid;");
            if (!isStatic && !w.Gcm) w.Line("global::XLua.ObjectTranslator translator;");
            string outs = "0x" + convs.ToString("x") + ", out gen_value0, out gen_value1, out gen_value2, out gen_valid)";
            if (isStatic) w.Line(Api + ".GetValues(L, " + outs + ";");
            else w.Line(Self(type, c).Replace("FastGetCSObj(translator, L, 1)", "GetSelfAndValues(L, out translator, " + outs) + ";");
            return reads;
        }

        static bool JustLuaType(ITypeSymbol t, Compilation c)
        {
            return NoTranslator.Contains(Full(t, c));
        }

        // TemplateCommon CallNeedTranslator over the method's own parameters.
        static bool CallNeedsTranslator(IMethodSymbol m, Compilation c)
        {
            if (!m.IsStatic) return true;
            if (!m.ReturnsVoid && !JustLuaType(m.ReturnType, c)) return true;
            return m.Parameters.Any(p => p.IsParamsArray() || !JustLuaType(p.Type, c));
        }

        // ---- class wrappers (LuaClassWrap.tpl.txt) ----

        static readonly Dictionary<string, string> OpMeta = new Dictionary<string, string>
        {
            { "op_Addition", "__AddMeta" }, { "op_Subtraction", "__SubMeta" }, { "op_Multiply", "__MulMeta" }, { "op_Division", "__DivMeta" },
            { "op_Equality", "__EqMeta" }, { "op_UnaryNegation", "__UnmMeta" }, { "op_LessThan", "__LTMeta" }, { "op_LessThanOrEqual", "__LEMeta" },
            { "op_Modulus", "__ModMeta" }, { "op_BitwiseAnd", "__BandMeta" }, { "op_BitwiseOr", "__BorMeta" }, { "op_ExclusiveOr", "__BxorMeta" },
            { "op_OnesComplement", "__BnotMeta" }, { "op_LeftShift", "__ShlMeta" }, { "op_RightShift", "__ShrMeta" },
        };

        static readonly Dictionary<string, string> OpSymbol = new Dictionary<string, string>
        {
            { "op_Addition", "+" }, { "op_Subtraction", "-" }, { "op_Multiply", "*" }, { "op_Division", "/" }, { "op_Equality", "==" },
            { "op_UnaryNegation", "-" }, { "op_LessThan", "<" }, { "op_LessThanOrEqual", "<=" }, { "op_Modulus", "%" }, { "op_BitwiseAnd", "&" },
            { "op_BitwiseOr", "|" }, { "op_ExclusiveOr", "^" }, { "op_OnesComplement", "~" }, { "op_LeftShift", "<<" }, { "op_RightShift", ">>" },
        };

        sealed class Writer
        {
            readonly StringBuilder sb = new StringBuilder();
            public int Indent;
            public bool Gcm;   // GEN_CODE_MINIMIZE wrappers (GcmParameters)

            public Writer Line(string text = "")
            {
                if (text.Length > 0) sb.Append(' ', Indent * 4).Append(text);
                sb.Append('\n');
                return this;
            }

            public Writer Open(string text)
            {
                Line(text);
                Line("{");
                Indent++;
                return this;
            }

            public Writer Close(string suffix = "")
            {
                Indent--;
                return Line("}" + suffix);
            }

            public override string ToString()
            {
                return sb.ToString();
            }
        }

        static TypeModel ClassModel(INamedTypeSymbol type, MemberContext ctx)
        {
            var c = ctx.Compilation;
            var info = ctx.Build(type);
            string luaName = Names.Clr(type);
            string cs = Names.Cs(type);
            string className = ClassName(luaName);
            var w = new Writer { Indent = 1, Gcm = ctx.Gcm };

            int objMethods = 0, objGetters = 0, objSetters = 0, clsFields = 1, clsGetters = 0, clsSetters = 0;
            foreach (var m in info.Methods) { if (m.IsStatic) clsFields++; else objMethods++; }
            foreach (var e in info.Events) { if (e.IsStatic) clsFields++; else objMethods++; }
            foreach (var g in info.Getters) { if (g.IsStatic) { if (g.ReadOnly) clsFields++; else clsGetters++; } else objGetters++; }
            foreach (var s in info.Setters) { if (s.IsStatic) clsSetters++; else objSetters++; }
            foreach (var l in info.Lazy)
            {
                switch (l.Index)
                {
                    case "CLS_IDX": clsFields++; break;
                    case "CLS_GETTER_IDX": clsGetters++; break;
                    case "CLS_SETTER_IDX": clsSetters++; break;
                    case "METHOD_IDX": objMethods++; break;
                    case "GETTER_IDX": objGetters++; break;
                    case "SETTER_IDX": objSetters++; break;
                }
            }
            bool isArray = false; // only named types are wrapped
            bool hasIndexer = isArray || info.Indexers.Count > 0;
            bool hasNewIndexer = isArray || info.NewIndexers.Count > 0;

            w.Line("// " + luaName);
            w.Open("internal static class " + className);
            w.Open("internal static void __Register(global::System.IntPtr L)");
            w.Line(FindTranslator);
            w.Line("global::System.Type type = typeof(" + cs + ");");
            w.Line(Utils + ".BeginObjectRegister(type, L, translator, " + info.Operators.Count + ", " + objMethods + ", " + objGetters + ", " + objSetters + ");");
            foreach (var op in info.Operators)
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".OBJ_META_IDX, \"" + OpMeta[op.Name].Replace("Meta", "").ToLowerInvariant() + "\", " + Member(w, OpMeta[op.Name]) + ");");
            foreach (var m in info.Methods.Where(m => !m.IsStatic))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".METHOD_IDX, " + Names.Literal(m.Name) + ", " + Member(w, "_m_" + m.Key) + ");");
            foreach (var e in info.Events.Where(e => !e.IsStatic))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".METHOD_IDX, " + Names.Literal(e.Name) + ", " + Member(w, "_e_" + e.Name) + ");");
            foreach (var g in info.Getters.Where(g => !g.IsStatic))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".GETTER_IDX, " + Names.Literal(g.Name) + ", " + Member(w, "_g_get_" + g.Name) + ");");
            foreach (var s in info.Setters.Where(s => !s.IsStatic))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".SETTER_IDX, " + Names.Literal(s.Name) + ", " + Member(w, "_s_set_" + s.Name) + ");");
            foreach (var l in info.Lazy.Where(l => !l.IsStatic)) LazyRegistration(w, l);
            NativeFields(w, type, c);
            NativeMaths(w, info, c, false);
            w.Line(Utils + ".EndObjectRegister(type, L, translator, " + (hasIndexer ? Member(w, "__CSIndexer") : "null") + ", " + (hasNewIndexer ? Member(w, "__NewIndexer") : "null") + ", null, null, null);");
            w.Line();
            w.Line(Utils + ".BeginClassRegister(type, L, " + Member(w, "__CreateInstance") + ", " + clsFields + ", " + clsGetters + ", " + clsSetters + ");");
            foreach (var m in info.Methods.Where(m => m.IsStatic))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".CLS_IDX, " + Names.Literal(m.Name) + ", " + Member(w, "_m_" + m.Key) + ");");
            foreach (var e in info.Events.Where(e => e.IsStatic))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".CLS_IDX, " + Names.Literal(e.Name) + ", " + Member(w, "_e_" + e.Name) + ");");
            foreach (var g in info.Getters.Where(g => g.IsStatic && g.ReadOnly))
                w.Line(Utils + ".RegisterObject(L, translator, " + Utils + ".CLS_IDX, " + Names.Literal(g.Name) + ", " + cs + "." + Escape(g.Name) + ");");
            foreach (var g in info.Getters.Where(g => g.IsStatic && !g.ReadOnly))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".CLS_GETTER_IDX, " + Names.Literal(g.Name) + ", " + Member(w, "_g_get_" + g.Name) + ");");
            foreach (var s in info.Setters.Where(s => s.IsStatic))
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".CLS_SETTER_IDX, " + Names.Literal(s.Name) + ", " + Member(w, "_s_set_" + s.Name) + ");");
            foreach (var l in info.Lazy.Where(l => l.IsStatic)) LazyRegistration(w, l);
            NativeMaths(w, info, c, true);
            w.Line(Utils + ".EndClassRegister(type, L, translator);");
            w.Close();

            Constructor(w, info, c);
            if (hasIndexer) Indexer(w, info, c);
            if (hasNewIndexer) NewIndexer(w, info, c);
            foreach (var op in info.Operators) Operator(w, info, op, c);
            foreach (var m in info.Methods) Method(w, info, m, ctx);
            foreach (var g in info.Getters.Where(g => !(g.IsStatic && g.ReadOnly))) Getter(w, info, g, c);
            foreach (var s in info.Setters) Setter(w, info, s, c);
            foreach (var e in info.Events) Event(w, info, e, c);
            w.Close();

            return new TypeModel
            {
                LuaName = luaName,
                TypeofExpr = Names.Typeof(type),
                ClassName = className,
                Source = w.ToString(),
                Manifest = ClassManifest(info, luaName),
                Dropped = string.Join("\n", info.Dropped),
                NoOps = string.Join("\n", info.NoOps.Distinct()),
                Fallbacks = string.Join("\n", info.Lazy.Where(l => l.Reason != null).Select(l => l.Name + ": " + l.Reason)),
                LinkXml = LazyLinkLines(type, info),
                ObfuzLines = LazyLinkLines(type, info),
                StructUses = StructUses(type, info),
                DelegateUses = DelegateUses(type, info),
            };
        }

        // A DoNotGen member, or a member left to reflection with its reason
        // (BindingApi.RegisterFallback, section 5.5): the reason text is
        // compiled only where the first use logs it.
        static void LazyRegistration(Writer w, LazyMember l)
        {
            string args = "L, " + Utils + "." + l.Index + ", " + Names.Literal(l.Name) + ", type, global::XLua.LazyMemberTypes." + l.MemberType + ", "
                + (l.IsStatic ? "true" : "false");
            if (l.Reason == null)
            {
                w.Line(Utils + ".RegisterLazyFunc(" + args + ");");
                return;
            }
            w.Line("#if UNITY_EDITOR || DEVELOPMENT_BUILD || XLUA_GENERAL");
            w.Line("global::XLua.Binding.BindingApi.RegisterFallback(" + args + ", " + Names.Literal(l.Reason) + ");");
            w.Line("#else");
            w.Line("global::XLua.Binding.BindingApi.RegisterFallback(" + args + ", null);");
            w.Line("#endif");
        }

        // The per-member try/catch; GCM wrappers leave it to the C# entry.
        static void Try(Writer w)
        {
            if (w.Gcm) return;
            w.Line("try");
            w.Line("{");
            w.Indent++;
        }

        // instance: the wrapper of an instance member, whose error says when the object is missing.
        static void Catch(Writer w, bool instance = false)
        {
            if (w.Gcm) return;
            w.Indent--;
            w.Line("}");
            w.Line("catch (global::System.Exception gen_e)");
            w.Line("{");
            w.Line(instance ? "    return global::XLua.Binding.BindingApi.InstanceException(L, gen_e);"
                : "    return " + LuaAPI + ".luaL_error(L, \"c# exception:\" + global::XLua.Binding.BindingApi.ExceptionText(gen_e));");
            w.Line("}");
        }

        static void Function(Writer w, string name, string visibility = "static")
        {
            w.Line();
            if (w.Gcm)
            {
                w.Open("static int " + name + GcmParameters);
                return;
            }
            w.Line(Callback);
            w.Open(visibility + " int " + name + "(global::System.IntPtr L)");
        }

        // A member function as the registration names it: GCM binds it to the translator.
        static string Member(Writer w, string name)
        {
            return w.Gcm ? "translator." + name : name;
        }

        // The translator lookup at the top of a member function; the GCM entry passes it.
        static void FindTranslatorLine(Writer w)
        {
            if (!w.Gcm) w.Line(FindTranslator);
        }

        // The number of arguments: lua_gettop, or the GCM entry's parameter.
        static string Top(Writer w)
        {
            return w.Gcm ? "gen_param_count" : LuaAPI + ".lua_gettop(L)";
        }

        static void ParamCount(Writer w)
        {
            if (!w.Gcm) w.Line("int gen_param_count = " + LuaAPI + ".lua_gettop(L);");
        }

        static int CountIn(IParameterSymbol[] ps)
        {
            return ps.Count(p => p.RefKind != RefKind.Out);
        }

        static int CountOut(IParameterSymbol[] ps)
        {
            return ps.Count(p => p.RefKind != RefKind.None && !MemberContext.IsInParam(p));
        }

        static string Arguments(IParameterSymbol[] ps, int count)
        {
            return string.Join(", ", ps.Take(count).Select(p => Modifier(p) + Local(p)));
        }

        // The type arguments of a call: the constraint each type parameter stands
        // for (Effective). Left to inference, the call can be ambiguous with
        // another generic overload (CS0121) or bind a method that is not generic.
        // Extension methods keep the inference, which gives the type of `this`.
        static string TypeArguments(IMethodSymbol m, Compilation c)
        {
            return m.IsGenericMethod ? "<" + string.Join(", ", m.TypeParameters.Select(t => Cs(t, c))) + ">" : "";
        }

        // The object an instance method is called on. C# leaves overrides out of
        // overload resolution and prefers any method that the derived class
        // declares and the arguments convert to: with `override F(int)` next to
        // `F(long)`, x.F(1) calls F(long). Such an override is called through the
        // class that declares the method first, which ends in the same override.
        // So is an inherited overload (MemberContext.InheritedOverloads) that a
        // method of a nearer class would take the arguments of.
        static string Receiver(INamedTypeSymbol type, Overload o, int real, Compilation c, out bool cast)
        {
            var m = o.Method;
            var declared = m;
            while (declared.OverriddenMethod != null) declared = declared.OverriddenMethod;
            cast = false;
            int written = ExplicitDefaults(o, real) == "" ? real : o.Parameters.Length;
            for (var t = type; t != null && !SymbolEqualityComparer.Default.Equals(t, declared.ContainingType); t = t.BaseType)
            {
                if (t.GetMembers(m.Name).OfType<IMethodSymbol>().Any(x => x.MethodKind == MethodKind.Ordinary && !x.IsOverride
                    && c.IsSymbolAccessibleWithin(x, c.Assembly) && (Applicable(x, o.Parameters, real, c) || Applicable(x, o.Parameters, written, c)))) cast = true;
            }
            return cast ? "((" + Names.Cs(declared.ContainingType) + ")gen_to_be_invoked)" : "gen_to_be_invoked";
        }

        // Whether a call with the first `count` parameters as arguments could call x.
        static bool Applicable(IMethodSymbol x, IParameterSymbol[] ps, int count, Compilation c)
        {
            var xs = x.Parameters;
            bool hasParams = xs.Length > 0 && xs[xs.Length - 1].IsParams;
            for (int i = 0; i < count; i++)
            {
                if (i >= xs.Length && !hasParams) return false;
                var p = xs[Math.Min(i, xs.Length - 1)];
                bool byRef = ps[i].RefKind != RefKind.None && !MemberContext.IsInParam(ps[i]);
                if (byRef != (p.RefKind != RefKind.None && !MemberContext.IsInParam(p))) return false;
                var from = Effective(ps[i].Type, c);
                Func<ITypeSymbol, bool> takes = to => Names.IsOpen(to)
                    || (byRef ? SymbolEqualityComparer.Default.Equals(from, to) : c.HasImplicitConversion(from, to));
                if (!takes(p.Type) && !(p.IsParams && p.Type is IArrayTypeSymbol a && takes(a.ElementType))) return false;
            }
            return xs.Skip(count).All(p => p.IsOptional || p.IsParams);
        }

        // The arguments for the trailing optional parameters a call leaves out
        // (Generator.cs explicitDefaultArguments), when leaving them out is
        // ambiguous: another method or constructor of that name takes the same
        // leading parameter types and fills the rest with defaults too, such as
        // Unity 6000.6's PhysicsScene2D.GetRayIntersection(Ray, float, int = -5)
        // next to (Ray, float, int = -5, Allocator = ...) (CS0121). Written out,
        // the call binds the method that takes them all. "" when the call is not
        // ambiguous and when a default cannot be written as a constant. always:
        // also when it is not ambiguous, for a call through a base class
        // (Receiver), whose defaults can differ.
        static string ExplicitDefaults(Overload o, int real, bool always = false)
        {
            var m = o.Method;
            if (o.DefaultCount <= 0) return "";
            if (o.IsExtension) real++; // the `this` argument
            var ps = m.Parameters;
            var others = new List<IMethodSymbol>();
            if (m.MethodKind == MethodKind.Constructor)
            {
                others.AddRange(m.ContainingType.InstanceConstructors.Where(x => x.DeclaredAccessibility == Accessibility.Public));
            }
            else
            {
                // Like reflection's GetMember with FlattenHierarchy: the public
                // methods of the type and its base types, without the ones an
                // override in the chain replaces.
                var overridden = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
                for (var t = m.ContainingType; t != null; t = t.BaseType)
                {
                    foreach (var x in t.GetMembers(m.Name).OfType<IMethodSymbol>())
                    {
                        if (x.MethodKind != MethodKind.Ordinary || x.DeclaredAccessibility != Accessibility.Public) continue;
                        if (overridden.Contains(x)) continue;
                        for (var b = x.OverriddenMethod; b != null; b = b.OverriddenMethod) overridden.Add(b);
                        others.Add(x);
                    }
                }
            }
            bool ambiguous = false;
            foreach (var other in others)
            {
                if (SymbolEqualityComparer.Default.Equals(other, m)) continue;
                var ops = other.Parameters;
                if (ops.Length < real) continue; // as many: F(1) binds F(int) and not F(int, int = 5), whose result can differ
                bool same = true;
                for (int i = 0; i < real && same; i++) same = (Names.IsOpen(ops[i].Type) || SymbolEqualityComparer.Default.Equals(ops[i].Type, ps[i].Type)) && (ops[i].RefKind == RefKind.None) == (ps[i].RefKind == RefKind.None);
                for (int i = real; i < ops.Length && same; i++) same = ops[i].IsOptional || ops[i].IsParams;
                if (same)
                {
                    ambiguous = true;
                    break;
                }
            }
            if (!ambiguous && !always) return "";
            var args = new List<string>();
            for (int i = real; i < ps.Length; i++)
            {
                string literal = DefaultLiteral(ps[i]);
                if (literal == null) return "";
                args.Add(literal);
            }
            return (real > 0 ? ", " : "") + string.Join(", ", args);
        }

        // A parameter's default value as a C# expression of its type, or null.
        static string DefaultLiteral(IParameterSymbol p)
        {
            if (p.IsParamsArray()) return "new " + Names.Cs(p.Type) + " { }";
            if (!p.IsOptional || (p.RefKind != RefKind.None && p.RefKind != RefKind.In) || !p.HasExplicitDefaultValue) return null;
            if (Names.IsOpen(p.Type)) return null;
            string name = Names.Cs(p.Type);
            object v = p.ExplicitDefaultValue;
            if (v == null) return "default(" + name + ")";
            string text = ConstantText(v);
            return text == null ? null : "(" + name + ")(" + text + ")";
        }

        static string ConstantText(object v)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            switch (v)
            {
                case bool b: return b ? "true" : "false";
                case string s: return Names.Literal(s);
                case char ch: return ((int)ch).ToString(inv);
                case sbyte _: case byte _: case short _: case ushort _: case int _: case uint _: case long _: case ulong _:
                    return ((IFormattable)v).ToString(null, inv);
                case float f:
                    if (float.IsNaN(f)) return "float.NaN";
                    if (float.IsPositiveInfinity(f)) return "float.PositiveInfinity";
                    if (float.IsNegativeInfinity(f)) return "float.NegativeInfinity";
                    return f.ToString("R", inv) + "F";
                case double d:
                    if (double.IsNaN(d)) return "double.NaN";
                    if (double.IsPositiveInfinity(d)) return "double.PositiveInfinity";
                    if (double.IsNegativeInfinity(d)) return "double.NegativeInfinity";
                    return d.ToString("R", inv) + "D";
                case decimal m: return m.ToString(inv) + "M";
                default: return null;
            }
        }

        // C# makes `new T(...)` set the required members of T (C# 11), which would
        // overwrite what the constructor and the initializers give them.
        // Such a constructor is called through reflection (BindingApi.Construct).
        static bool NeedsReflection(ITypeSymbol type, IMethodSymbol constructor)
        {
            return MemberContext.HasRequiredMembers(type) && !constructor.GetAttributes().Any(a => a.AttributeClass != null
                && a.AttributeClass.ToDisplayString() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute");
        }

        // new T()
        static string New(ITypeSymbol type)
        {
            string cs = Names.Cs(type);
            return NeedsReflection(type, ((INamedTypeSymbol)type).InstanceConstructors.First(c => c.Parameters.Length == 0))
                ? "(" + cs + ")" + Api + ".Construct(typeof(" + cs + "), new global::System.Type[0], null)" : "new " + Constructed(type) + "()";
        }

        // The type after `new`: C# does not take tuple syntax there (CS8181).
        static string Constructed(ITypeSymbol type)
        {
            if (!type.IsTupleType) return Names.Cs(type);
            return "global::System.ValueTuple<" + string.Join(", ", ((INamedTypeSymbol)type).TypeArguments.Select(Names.Cs)) + ">";
        }

        // var gen_ret = new T(arguments);
        static void Construct(Writer w, INamedTypeSymbol type, Overload overload, int real)
        {
            string cs = Names.Cs(type);
            var ps = overload.Parameters;
            if (!NeedsReflection(type, overload.Method))
            {
                w.Line("var gen_ret = new " + Constructed(type) + "(" + Arguments(ps, real) + ExplicitDefaults(overload, real) + ");");
                return;
            }
            w.Line("var __args = new object[] { " + string.Join(", ", ps.Select((p, i) => i >= real ? DefaultLiteral(p) ?? "default(" + Names.Cs(p.Type) + ")"
                : p.RefKind == RefKind.Out ? "null" : Local(p))) + " };");
            w.Line("var gen_ret = (" + cs + ")" + Api + ".Construct(typeof(" + cs + "), new global::System.Type[] { "
                + string.Join(", ", ps.Select(p => "typeof(" + Names.Cs(p.Type) + ")" + (p.RefKind == RefKind.None ? "" : ".MakeByRefType()"))) + " }, __args);");
            for (int i = 0; i < real; i++)
            {
                if (ps[i].RefKind != RefKind.None) w.Line(Local(ps[i]) + " = (" + Names.Cs(ps[i].Type) + ")__args[" + i + "];");
            }
        }

        // Before the call: a local for each argument. Lua passes nothing for an
        // out parameter, so the arguments after it move up.
        static void ReadArguments(Writer w, IParameterSymbol[] ps, int count, int offset, bool hasParams, Compilation c)
        {
            int inPos = 0;
            for (int pi = 0; pi < count; pi++)
            {
                var p = ps[pi];
                if (p.RefKind == RefKind.Out) w.Line(Cs(p.Type, c) + " " + Local(p) + ";");
                else w.Line(Cast(p.Type, ++inPos + offset, Local(p), true, hasParams && pi == ps.Length - 1, c) + ";");
            }
        }

        // After the call: by-ref results are pushed, ref structs updated in place.
        static void PushResults(Writer w, IParameterSymbol[] ps, int count, int offset, Compilation c)
        {
            int inPos = 0;
            for (int pi = 0; pi < count; pi++)
            {
                var p = ps[pi];
                if (p.RefKind != RefKind.Out) inPos++;
                if (p.RefKind != RefKind.None && !MemberContext.IsInParam(p))
                {
                    w.Line(Push(p.Type, Local(p), c) + ";");
                    if (p.RefKind != RefKind.Out && NeedUpdate(p.Type, c)) w.Line(Update(p.Type, inPos + offset, Local(p), c) + ";");
                }
            }
        }

        // Overload selection (ObjectCasters.cs OverloadScore, owner decision
        // 2026-10-19): when two candidates can match the same arguments with
        // different costs, every matching candidate is scored with
        // BindingApi.ArgScore and the cheapest is called; equal costs keep this
        // order, a cost of 0 is taken at once. Otherwise the candidates are
        // tried in order, as before. The kinds and the analysis below are
        // OverloadScore's, on Roslyn symbols.
        sealed class Candidate
        {
            public string Head;                  // the checks before Types': the count or the self, or null
            public int Start;                    // the Lua stack position of the first type
            public List<ITypeSymbol> Types = new List<ITypeSymbol>();   // checked types by position from Start
            public bool[] Scored;                // which of Types are scored
            public int Required;                 // Types without a params element
            public bool HasParams;               // also when the params array is left out with the defaults
            public bool ParamsElement;           // the last of Types is a params element: every element is scored
            public string Top;                   // the argument count expression
            public bool DefaultUsed;
            public Action Body;
        }

        const int KindOther = 0, KindInt32 = 1, KindInt64 = 2, KindUInt64 = 3, KindSmallInteger = 4, KindDouble = 5,
            KindSingle = 6, KindDecimal = 7, KindObject = 8, KindString = 9, KindBytes = 10, KindBoolean = 11, KindNullable = 16;
        const int MaskNil = 1, MaskBoolean = 2, MaskLightUserdata = 4, MaskNumber = 8, MaskString = 16, MaskTable = 32,
            MaskFunction = 64, MaskUserdata = 128, MaskAll = 511;
        const int MaskScored = MaskBoolean | MaskLightUserdata | MaskNumber | MaskString | MaskUserdata;

        static ITypeSymbol NullableArgument(ITypeSymbol t)
        {
            return t is INamedTypeSymbol n && n.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ? n.TypeArguments[0] : null;
        }

        static int ScoreKind(ITypeSymbol t, Compilation c)
        {
            t = Effective(t, c);
            var inner = NullableArgument(t);
            if (inner != null) return ScoreKind(inner, c) | KindNullable;
            switch (t.SpecialType)
            {
                case SpecialType.System_Int32: return KindInt32;
                case SpecialType.System_Int64: return KindInt64;
                case SpecialType.System_UInt64: return KindUInt64;
                case SpecialType.System_SByte:
                case SpecialType.System_Byte:
                case SpecialType.System_Int16:
                case SpecialType.System_UInt16:
                case SpecialType.System_UInt32:
                case SpecialType.System_Char: return KindSmallInteger;
                case SpecialType.System_Double: return KindDouble;
                case SpecialType.System_Single: return KindSingle;
                case SpecialType.System_Decimal: return KindDecimal;
                case SpecialType.System_Object: return KindObject;
                case SpecialType.System_String: return KindString;
                case SpecialType.System_Boolean: return KindBoolean;
            }
            if (t is IArrayTypeSymbol a && a.Rank == 1 && a.ElementType.SpecialType == SpecialType.System_Byte) return KindBytes;
            return KindOther;
        }

        // BindingApi.ArgScore for one argument, or ArgScores for the
        // arguments from idx to last (the elements of a params array).
        static bool IsNumericKind(int kind)
        {
            kind &= KindNullable - 1;
            return kind >= KindInt32 && kind <= KindDecimal;
        }

        static string ScoreCall(ITypeSymbol t, int idx, Compilation c, string last = null)
        {
            int kind = ScoreKind(t, c);
            var underlying = NullableArgument(Effective(t, c)) ?? t;
            bool other = (kind & (KindNullable - 1)) == KindOther;
            // Only a C# object's type needs the translator.
            string type = other ? "typeof(" + Cs(underlying, c) + ")" : "null", translator = other ? "translator" : "null";
            if (last != null) return "global::XLua.Binding.BindingApi.ArgScores(" + translator + ", L, " + idx + ", " + last + ", " + kind + ", " + type + ")";
            return "global::XLua.Binding.BindingApi.ArgScore(" + translator + ", L, " + idx + ", " + kind + ", " + type + ")";
        }

        static int Mask(ITypeSymbol t, Compilation c)
        {
            if (t == null) return MaskAll;
            t = Effective(t, c);
            var inner = NullableArgument(t);
            if (inner != null) return MaskNil | Mask(inner, c);
            switch (ScoreKind(t, c))
            {
                case KindInt32:
                case KindSmallInteger:
                case KindDouble:
                case KindSingle:
                    return MaskNumber;
                case KindInt64:
                case KindUInt64:
                case KindDecimal:
                    return MaskNumber | MaskUserdata;
                case KindObject:
                    return MaskAll;
                case KindString:
                    return MaskString | MaskNil;
                case KindBytes:
                    return MaskString | MaskNil | MaskUserdata;
                case KindBoolean:
                    return MaskBoolean;
            }
            if (t.SpecialType == SpecialType.System_IntPtr) return MaskLightUserdata;
            return MaskNil | MaskTable | MaskFunction | MaskUserdata;
        }

        static bool Related(ITypeSymbol a, ITypeSymbol b, Compilation c)
        {
            if (a == null || b == null) return true;
            a = Effective(a, c);
            b = Effective(b, c);
            a = NullableArgument(a) ?? a;
            b = NullableArgument(b) ?? b;
            return SymbolEqualityComparer.Default.Equals(a, b) || ScoreKind(a, c) != KindOther || ScoreKind(b, c) != KindOther
                || a.TypeKind == TypeKind.Interface || b.TypeKind == TypeKind.Interface
                || a.TypeKind == TypeKind.TypeParameter || b.TypeKind == TypeKind.TypeParameter
                || c.HasImplicitConversion(a, b) || c.HasImplicitConversion(b, a);
        }

        static ITypeSymbol ScoredAt(Candidate k, int pos)
        {
            int i = pos - k.Start;
            return i >= 0 && i < k.Types.Count && k.Scored[i] ? k.Types[i] : null;
        }

        static bool Accepts(Candidate k, int top)
        {
            int n = top - k.Start + 1;
            return n >= k.Required && (k.ParamsElement || n <= k.Required);
        }

        static int Penalty(Candidate k)
        {
            return (k.HasParams ? 2 : 0) + (k.DefaultUsed ? 1 : 0);
        }

        static bool NeedsScore(List<Candidate> ks, Compilation c)
        {
            for (int i = 0; i < ks.Count; i++)
            {
                for (int j = i + 1; j < ks.Count; j++)
                {
                    Candidate a = ks[i], b = ks[j];
                    int last = Math.Max(a.Start + a.Types.Count, b.Start + b.Types.Count);
                    for (int top = 0; top <= last; top++)
                    {
                        if (!Accepts(a, top) || !Accepts(b, top)) continue;
                        // Params elements after the first are scored but not checked.
                        if (a.HasParams || b.HasParams) return true;
                        bool differ = Penalty(a) != Penalty(b), match = true;
                        for (int pos = 1; pos <= top && match; pos++)
                        {
                            ITypeSymbol ta = ScoredAt(a, pos), tb = ScoredAt(b, pos);
                            int m = Mask(ta, c) & Mask(tb, c);
                            if (!Related(ta, tb, c)) m &= ~MaskUserdata;
                            if (m == 0) match = false;
                            else if (!SymbolEqualityComparer.Default.Equals(ta, tb) && (m & MaskScored) != 0) differ = true;
                        }
                        if (match && differ) return true;
                    }
                }
            }
            return false;
        }

        static bool Scores(List<Candidate> ks, Compilation c)
        {
            return ks.Count > 1 && NeedsScore(ks, c);
        }

        // Whether Dispatch's scores need the translator: for C# objects and object.
        static bool ScoresNeedTranslator(List<Candidate> ks, Compilation c)
        {
            if (!Scores(ks, c)) return false;
            foreach (var k in ks)
            {
                for (int t = 0; t < k.Types.Count; t++)
                {
                    int kind = ScoreKind(k.Types[t], c) & (KindNullable - 1);
                    if (k.Scored[t] && (kind == KindOther || kind == KindObject)) return true;
                }
            }
            return false;
        }

        // A candidate's checks: Head, then each of Types at its position.
        // scored: in a scored group, where the checks of the scored positions
        // read what the costs need anyway (ScoredCheck).
        static string CondFor(Candidate k, Compilation c, bool scored)
        {
            var parts = new List<string>();
            if (k.Head != null) parts.Add(k.Head);
            for (int t = 0; t < k.Types.Count; t++)
            {
                bool isParams = k.ParamsElement && t == k.Types.Count - 1;
                parts.Add((scored && k.Scored[t] && !isParams ? ScoredCheck(k.Types[t], k.Start + t, c) : null) ?? Check(k.Types[t], k.Start + t, isParams, c));
            }
            return string.Join(" && ", parts);
        }

        // Whether a scored C# object parameter is checked and costed in one
        // call (BindingApi.CheckedArgScore): object, or a type that Check
        // tests with translator.Assignable and the costs see as itself (kind
        // 0, not Nullable<>).
        static bool CheckedObject(ITypeSymbol t, Compilation c)
        {
            int kind = ScoreKind(t, c);
            return kind == KindObject || (kind == KindOther && Check(t, 0, false, c) == "translator.Assignable<" + Cs(t, c) + ">(L, 0)");
        }

        // Check in a scored group, or null where Check stays: a number's
        // check from its number kind (gen_n<idx>, read here at the first
        // use), which NumberScore needs anyway, and a C# object's check from
        // CheckedArgScore, whose cost it keeps in gen_s<idx>. Each replaces
        // Check's exact test: xlua_number_kind is 0 for anything but a number,
        // 1 for a number without an integer value (xlua_isinteger_number
        // false), 2 to 5 for one with an integer value.
        static string ScoredCheck(ITypeSymbol t, int idx, Compilation c)
        {
            string i = idx.ToString(), n = "gen_n" + i;
            string number = "(" + n + " < 0 ? (" + n + " = " + LuaAPI + ".xlua_number_kind(L, " + i + ")) : " + n + ")";
            string check = Check(t, idx, false, c);
            switch (ScoreKind(t, c))
            {
                case KindInt32:
                case KindSmallInteger:
                    if (check == LuaAPI + ".xlua_isinteger_number(L, " + i + ")") return number + " >= 2";
                    break;
                case KindInt64:
                case KindUInt64:
                    string big = ScoreKind(t, c) == KindInt64 ? "lua_isint64" : "lua_isuint64";
                    if (check == "(" + LuaAPI + ".xlua_isinteger_number(L, " + i + ") || " + LuaAPI + "." + big + "(L, " + i + "))")
                        return "(" + number + " >= 2 || " + LuaAPI + "." + big + "(L, " + i + "))";
                    break;
                case KindDouble:
                case KindSingle:
                    if (check == LuaTypes + ".LUA_TNUMBER == " + LuaAPI + ".lua_type(L, " + i + ")") return number + " != 0";
                    break;
                case KindDecimal:
                    if (check == "(" + LuaTypes + ".LUA_TNUMBER == " + LuaAPI + ".lua_type(L, " + i + ") || translator.IsDecimal(L, " + i + "))")
                        return "(" + number + " != 0 || translator.IsDecimal(L, " + i + "))";
                    break;
                case KindObject:
                case KindOther:
                    if (CheckedObject(t, c))
                        return "(gen_s" + i + " = global::XLua.Binding.BindingApi.CheckedArgScore(translator, L, " + i + ", typeof(" + Cs(t, c) + "), ref gen_t" + i + ")) >= 0";
                    break;
            }
            return null;
        }

        // Whether ScoredCheck passes only for a number: an int, a smaller
        // integer type, double or float, whose number kind it read.
        static bool NumberFound(ITypeSymbol t, int idx, Compilation c)
        {
            int kind = ScoreKind(t, c);
            return (kind == KindInt32 || kind == KindSmallInteger || kind == KindDouble || kind == KindSingle) && ScoredCheck(t, idx, c) != null;
        }

        static void Dispatch(Writer w, List<Candidate> ks, Compilation c)
        {
            if (!Scores(ks, c))
            {
                foreach (var k in ks)
                {
                    w.Open("if (" + CondFor(k, c, false) + ")");
                    k.Body();
                    w.Close();
                }
                return;
            }
            w.Line("int gen_pick = -1, gen_best = int.MaxValue, gen_score;");
            // The number kind of an argument, read once for all candidates,
            // and the cost of a C# object, which its check returns.
            var numbers = new SortedSet<int>();
            var objects = new SortedSet<int>();
            foreach (var k in ks)
            {
                for (int t = 0; t < k.Types.Count; t++)
                {
                    if (!k.Scored[t] || (k.ParamsElement && t == k.Types.Count - 1)) continue;
                    if (IsNumericKind(ScoreKind(k.Types[t], c))) numbers.Add(k.Start + t);
                    else if (CheckedObject(k.Types[t], c)) objects.Add(k.Start + t);
                }
            }
            if (numbers.Count > 0) w.Line("int " + string.Join(", ", numbers.Select(n => "gen_n" + n + " = -1")) + ";");
            // A C# object's cost (gen_s) and the lua_type its checks read once (gen_t).
            if (objects.Count > 0) w.Line("int " + string.Join(", ", objects.Select(n => "gen_s" + n + " = 0, gen_t" + n + " = -2")) + ";");
            w.Open("do");
            for (int i = 0; i < ks.Count; i++)
            {
                var k = ks[i];
                var parts = new List<string>();
                for (int t = 0; t < k.Types.Count; t++)
                {
                    if (!k.Scored[t]) continue;
                    if (k.ParamsElement && t == k.Types.Count - 1) parts.Add(ScoreCall(k.Types[t], k.Start + t, c, k.Top));
                    else if (IsNumericKind(ScoreKind(k.Types[t], c)))
                    {
                        int kind = ScoreKind(k.Types[t], c);
                        string n = "gen_n" + (k.Start + t);
                        // A number its check found (ScoredCheck): the number kind is not 0.
                        if (NumberFound(k.Types[t], k.Start + t, c)) parts.Add("global::XLua.Binding.BindingApi.NumberCost(" + n + ", " + kind + ")");
                        else parts.Add("global::XLua.Binding.BindingApi.NumberScore(L, " + (k.Start + t) + ", " + kind + ", ref " + n + ")");
                    }
                    else if (CheckedObject(k.Types[t], c)) parts.Add("gen_s" + (k.Start + t));
                    else parts.Add(ScoreCall(k.Types[t], k.Start + t, c));
                }
                string sum = parts.Count == 0 ? "" : (parts.Count == 1 ? parts[0] : "(" + string.Join(" + ", parts) + ")") + " * 4";
                int penalty = Penalty(k);
                string expr = sum.Length == 0 ? penalty.ToString() : (penalty == 0 ? sum : sum + " + " + penalty);
                w.Open("if (" + CondFor(k, c, true) + ")");
                w.Line("gen_score = " + expr + ";");
                w.Open("if (gen_score < gen_best)");
                w.Line("gen_best = gen_score;");
                w.Line("gen_pick = " + i + ";");
                w.Line("if (gen_score == 0) break;");
                w.Close();
                w.Close();
            }
            w.Close(" while (false);");
            for (int i = 0; i < ks.Count; i++)
            {
                w.Open("if (gen_pick == " + i + ")");
                ks[i].Body();
                w.Close();
            }
        }

        // A candidate's count check and its parameter checks, as Method and
        // Constructor write them.
        static Candidate CandidateFor(Overload o, int offset, string top, Compilation c)
        {
            var ps = o.Parameters;
            int real = ps.Length - o.DefaultCount;
            bool hasParams = ps.Length > 0 && ps[ps.Length - 1].IsParamsArray();
            // A call that leaves the params array out with the defaults takes no
            // more arguments than its parameters, as in emitted and reflection
            // wrappers: it dropped the others.
            bool paramsElement = hasParams && real == ps.Length;
            var k = new Candidate
            {
                Start = offset + 1, HasParams = hasParams, DefaultUsed = o.DefaultCount > 0, Top = top, ParamsElement = paramsElement,
                Required = CountIn(ps.Take(real).ToArray()) - (paramsElement ? 1 : 0),
            };
            k.Head = top + " " + (paramsElement ? ">=" : "==") + " " + (k.Required + offset);
            var scored = new List<bool>();
            for (int pi = 0; pi < real; pi++)
            {
                var p = ps[pi];
                bool isV = hasParams && pi == ps.Length - 1;
                var t = isV ? ((IArrayTypeSymbol)p.Type).ElementType : p.Type;
                if (p.RefKind != RefKind.Out)
                {
                    // checked at position Start + Types.Count, a params element when isV (ParamsElement)
                    k.Types.Add(t);
                    scored.Add(true);
                }
            }
            k.Scored = scored.ToArray();
            return k;
        }

        static void Constructor(Writer w, ClassInfo info, Compilation c)
        {
            var type = info.Type;
            string cs = Names.Cs(type);
            Function(w, "__CreateInstance");
            if (info.Constructors.Count == 0 && !type.IsValueType)
            {
                w.Line("return " + LuaAPI + ".luaL_error(L, " + Names.Literal(Display(type) + " does not have a constructor!") + ");");
                w.Close();
                return;
            }
            Try(w);
            FindTranslatorLine(w);
            bool hasZero = false;
            var candidates = new List<Candidate>();
            foreach (var o in info.Constructors)
            {
                var overload = o;
                var ps = o.Parameters;
                if (ps.Length == 0) hasZero = true;
                var k = CandidateFor(o, 1, Top(w), c);
                k.Body = () =>
                {
                    int real = ps.Length - overload.DefaultCount;
                    bool hasParams = ps.Length > 0 && ps[ps.Length - 1].IsParamsArray();
                    int outNum = CountOut(ps);
                    ReadArguments(w, ps, real, 1, hasParams, c);
                    Construct(w, type, overload, real);
                    if (outNum + 1 > 10) w.Line("global::XLua.Binding.BindingApi.EnsureStack(L, " + (outNum + 1) + ");");
                    w.Line(Push(type, "gen_ret", c) + ";");
                    PushResults(w, ps, real, 1, c);
                    w.Line("return " + (outNum + 1) + ";");
                };
                candidates.Add(k);
            }
            Dispatch(w, candidates, c);
            if (!hasZero && type.IsValueType)
            {
                w.Open("if (" + Top(w) + " == 1)");
                w.Line(Push(type, "default(" + cs + ")", c) + ";");
                w.Line("return 1;");
                w.Close();
            }
            Catch(w);
            w.Line("return global::XLua.Binding.BindingApi.InvalidArguments(L, " + Names.Literal("invalid arguments to " + Display(type) + " constructor!") + ", 2);");
            w.Close();
        }

        static string IndexerGet(IMethodSymbol getter, string obj, string key, Compilation c)
        {
            if (!MemberContext.IsRefReadOnly(getter.Parameters[0])) return obj + "[" + key + "]";
            if (OldCompilerFor(c)) return obj + "." + getter.Name + "(ref " + key + ")";
            return obj + "[ref " + key + "]";
        }

        static string IndexerSet(IMethodSymbol setter, string obj, string key, string value, Compilation c)
        {
            if (MemberContext.IsRefReadOnly(setter.Parameters[0]) && OldCompilerFor(c)) return obj + "." + setter.Name + "(ref " + key + ", " + value + ")";
            return IndexerGet(setter, obj, key, c) + " = " + value;
        }

        static bool OldCompilerFor(Compilation c)
        {
            return typeof(Compilation).Assembly.GetName().Version < new Version(4, 10);
        }

        // The int of a list's indexer is a position and does not wrap
        // (Utils.cs IndexIsPosition, LuaDLLBridge.cs xlua_checkindex).
        static bool IsPosition(IMethodSymbol accessor, Compilation c)
        {
            var type = accessor.ContainingType;
            return Full(accessor.Parameters[0].Type, c) == "System.Int32"
                && accessor.OriginalDefinition.Parameters[0].Type.TypeKind != TypeKind.TypeParameter
                && new[] { type }.Concat(type.AllInterfaces).Any(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IList_T
                    || Full(i, c) == "System.Collections.IList");
        }

        // The key of an indexer.
        static string IndexKey(IMethodSymbol accessor, string variable, Compilation c)
        {
            var type = accessor.Parameters[0].Type;
            if (IsPosition(accessor, c)) return Cs(type, c) + " " + variable + " = " + LuaAPI + ".xlua_checkindex(L, 2)";
            return Cast(type, 2, variable, true, false, c);
        }

        static void Indexer(Writer w, ClassInfo info, Compilation c)
        {
            var type = info.Type;
            Function(w, "__CSIndexer", "internal static");
            Try(w);
            // The usual indexer of a class, by an integer: the object and the key in
            // one native call. Everything else, errors too, goes the long way below.
            string integer = null;
            if (info.Indexers.Count == 1 && !IsStruct(type, c) && IntegerArgCaster.ContainsKey(Full(info.Indexers[0].Parameters[0].Type, c)))
                integer = Cs(info.Indexers[0].Parameters[0].Type, c);
            if (integer != null)
            {
                w.Line("long gen_value0, gen_value1, gen_value2;");
                w.Line("int gen_valid;");
                if (!w.Gcm) w.Line("global::XLua.ObjectTranslator translator;");
                w.Line("var gen_self = " + Api + ".GetSelfAndValues(L, out translator, 0x40, out gen_value0, out gen_value1, out gen_value2, out gen_valid) as " + Names.Cs(type) + ";");
                // A position outside int goes the long way too, to raise.
                bool position = IsPosition(info.Indexers[0], c);
                w.Open("if (gen_self != null && gen_valid != 0" + (position ? " && gen_value0 == unchecked((int)gen_value0)" : "") + ")");
                w.Line(integer + " gen_key = unchecked((" + integer + ")gen_value0);");
                w.Line(LuaAPI + ".lua_pushboolean(L, true);");
                w.Line(Push(info.Indexers[0].ReturnType, IndexerGet(info.Indexers[0], "gen_self", "gen_key", c), c) + ";");
                w.Line("return 2;");
                w.Close();
            }
            else
            {
                FindTranslatorLine(w);
            }
            var candidates = new List<Candidate>();
            foreach (var indexer in info.Indexers)
            {
                var getter = indexer;
                var key = indexer.Parameters[0];
                candidates.Add(new Candidate
                {
                    Head = Check(type, 1, false, c),
                    Start = 2, Types = { key.Type }, Scored = new[] { true }, Required = 1,
                    Body = () =>
                    {
                        w.Line(Self(type, c) + ";");
                        w.Line(IndexKey(getter, "index", c) + ";");
                        w.Line(LuaAPI + ".lua_pushboolean(L, true);");
                        w.Line(Push(getter.ReturnType, IndexerGet(getter, "gen_to_be_invoked", "index", c), c) + ";");
                        w.Line("return 2;");
                    },
                });
            }
            Dispatch(w, candidates, c);
            Catch(w);
            w.Line(LuaAPI + ".lua_pushboolean(L, false);");
            w.Line("return 1;");
            w.Close();
        }

        static void NewIndexer(Writer w, ClassInfo info, Compilation c)
        {
            var type = info.Type;
            Function(w, "__NewIndexer", "internal static");
            FindTranslatorLine(w);
            Try(w);
            var candidates = new List<Candidate>();
            foreach (var indexer in info.NewIndexers)
            {
                var setter = indexer;
                var key = setter.Parameters[0];
                var valueType = setter.Parameters[1].Type;
                // Chosen by the key, as reflection does; the value is only checked.
                candidates.Add(new Candidate
                {
                    Head = Check(type, 1, false, c),
                    Start = 2, Types = { key.Type, valueType }, Scored = new[] { true, false }, Required = 2,
                    Body = () =>
                    {
                        w.Line(Self(type, c) + ";");
                        w.Line(IndexKey(setter, "key", c) + ";");
                        if (IsStruct(valueType, c) || MemberContext.IsRefReadOnly(key))
                        {
                            w.Line(Cast(valueType, 3, "gen_value", true, false, c) + ";");
                            w.Line(IndexerSet(setter, "gen_to_be_invoked", "key", "gen_value", c) + ";");
                        }
                        else
                        {
                            w.Line(Cast(valueType, 3, "gen_to_be_invoked[key]", false, false, c) + ";");
                        }
                        if (NeedUpdate(type, c)) w.Line(Update(type, 1, "gen_to_be_invoked", c) + ";");
                        w.Line(LuaAPI + ".lua_pushboolean(L, true);");
                        w.Line("return 1;");
                    },
                });
            }
            Dispatch(w, candidates, c);
            Catch(w);
            w.Line(LuaAPI + ".lua_pushboolean(L, false);");
            w.Line("return 1;");
            w.Close();
        }

        static void Operator(Writer w, ClassInfo info, OperatorGroup op, Compilation c)
        {
            var type = info.Type;
            Function(w, OpMeta[op.Name]);
            if (op.Name != "op_UnaryNegation" && op.Name != "op_OnesComplement")
            {
                Try(w);
                FindTranslatorLine(w);
                var candidates = new List<Candidate>();
                foreach (var o in op.Overloads)
                {
                    var method = o;
                    var left = o.Parameters[0].Type;
                    var right = o.Parameters[1].Type;
                    candidates.Add(new Candidate
                    {
                        Start = 1, Types = { left, right }, Scored = new[] { true, true }, Required = 2,
                        Body = () =>
                        {
                            w.Line(Cast(left, 1, "leftside", true, false, c) + ";");
                            w.Line(Cast(right, 2, "rightside", true, false, c) + ";");
                            w.Line(Push(method.ReturnType, "leftside " + OpSymbol[op.Name] + " rightside", c) + ";");
                            w.Line("return 1;");
                        },
                    });
                }
                Dispatch(w, candidates, c);
                w.Line("return global::XLua.Binding.BindingApi.InvalidOperatorArguments(translator, L, typeof(" + Names.Cs(type) + "), " + Names.Literal(op.Name) + ");");
                Catch(w);
            }
            else
            {
                FindTranslatorLine(w);
                Try(w);
                w.Line(Cast(type, 1, "rightside", true, false, c) + ";");
                w.Line(Push(op.Overloads[0].ReturnType, OpSymbol[op.Name] + " rightside", c) + ";");
                Catch(w);
                w.Line("return 1;");
            }
            w.Close();
        }

        static void Method(Writer w, ClassInfo info, MethodGroup group, MemberContext ctx, string visibility = "static")
        {
            var c = ctx.Compilation;
            var type = info.Type;
            string cs = Names.Cs(type);
            bool many = group.Overloads.Count > 1;
            int offset = group.IsStatic ? 0 : 1;
            var candidates = new List<Candidate>();
            foreach (var o in group.Overloads)
            {
                var overload = o;
                var k = CandidateFor(o, offset, "gen_param_count", c);
                k.Body = () => MethodBody(w, type, group, overload, offset, c);
                candidates.Add(k);
            }
            Function(w, "_m_" + group.Key, visibility);
            Try(w);
            if (group.IsStatic && (group.Overloads.Any(o => CallNeedsTranslator(o.Method, c)) || (many && ScoresNeedTranslator(candidates, c)))) FindTranslatorLine(w);
            var first = group.Overloads[0];
            bool plain = !many && first.DefaultCount == 0 && first.Method.MethodKind != MethodKind.PropertyGet && first.Method.MethodKind != MethodKind.PropertySet
                && first.Parameters.All(p => p.RefKind == RefKind.None && !p.IsParamsArray());
            if (!many) CheckArguments(w, first.Parameters.Where(p => p.RefKind != RefKind.Out).ToList(), 1 + offset, c);
            var values = plain ? SelfAndValues(w, type, group.IsStatic, first.Parameters.Select(p => p.Type).ToList(), c) : null;
            if (values == null && !group.IsStatic) FindTranslatorAndSelf(w, type, c);
            if (many)
            {
                ParamCount(w);
                Dispatch(w, candidates, c);
            }
            else
            {
                w.Line("{");
                w.Indent++;
                if (values == null) candidates[0].Body();
                else MethodBody(w, type, group, first, offset, c, values);
                w.Close();
            }
            Catch(w, !group.IsStatic);
            if (many)
            {
                w.Line("return global::XLua.Binding.BindingApi.InvalidArguments(L, "
                    + Names.Literal("invalid arguments to " + Display(type) + "." + group.Overloads[0].Method.Name + "!") + ", " + offset + ");");
            }
            w.Close();
        }

        // XLUA_STRICT_ARGUMENTS: BindingApi.CheckArguments for a method with one
        // overload, which checks nothing by itself. Only when xLua was compiled
        // with the define, which alone gives it that method, so that this
        // assembly cannot disagree; otherwise the wrappers are what they were.
        static void CheckArguments(Writer w, List<IParameterSymbol> ps, int first, Compilation c)
        {
            if (ps.Count == 0) return;
            bool hasParams = ps[ps.Count - 1].IsParamsArray();
            var kinds = ps.Select((p, i) => ArgumentKind(hasParams && i == ps.Count - 1 ? ((IArrayTypeSymbol)Effective(p.Type, c)).ElementType : p.Type, c));
            CheckArguments(w, string.Concat(kinds) + (hasParams ? "*" : ""), first, c);
        }

        static void CheckArguments(Writer w, string kinds, int first, Compilation c)
        {
            if (c.GetTypeByMetadataName("XLua.Binding.BindingApi").GetMembers("CheckArguments").IsEmpty) return;
            w.Line(Api + ".CheckArguments(L, " + first + ", \"" + kinds + "\");");
        }

        // BindingApi.ArgumentKind.
        static char ArgumentKind(ITypeSymbol t, Compilation c)
        {
            string name = Full(t, c);
            return IntegerArgCaster.ContainsKey(name) ? 'i' : name == "System.Single" || name == "System.Double" ? 'n'
                : name == "System.Boolean" ? 'b' : IsStrictArg(Effective(t, c)) ? '-' : 'o';
        }

        // The call of one overload whose arguments matched, and its results.
        // values: the C# of each argument when SelfAndValues read them.
        static void MethodBody(Writer w, INamedTypeSymbol type, MethodGroup group, Overload o, int offset, Compilation c, List<string> values = null)
        {
            var m = o.Method;
            var ps = o.Parameters;
            int outNum = CountOut(ps);
            bool hasReturn = !m.ReturnsVoid;
            int real = ps.Length - o.DefaultCount;
            bool hasParams = ps.Length > 0 && ps[ps.Length - 1].IsParamsArray();
            if (m.Name == "get_Item" && m.MethodKind == MethodKind.PropertyGet)
            {
                w.Line(Cast(m.Parameters[0].Type, 2, "key", true, false, c) + ";");
                w.Line(Push(m.ReturnType, "gen_to_be_invoked[key]", c) + ";");
            }
            else if (m.Name == "set_Item" && m.MethodKind == MethodKind.PropertySet)
            {
                w.Line(Cast(m.Parameters[0].Type, 2, "key", true, false, c) + ";");
                w.Line(Cast(m.Parameters[1].Type, 3, "gen_value", true, false, c) + ";");
                w.Line("gen_to_be_invoked[key] = gen_value;");
            }
            else
            {
                if (values == null) ReadArguments(w, ps, real, offset, hasParams, c);
                for (int i = 0; values != null && i < ps.Length; i++) w.Line(Cs(ps[i].Type, c) + " " + Local(ps[i]) + " = " + values[i] + ";");
                string call;
                if (o.IsExtension)
                {
                    string args = Arguments(ps, real);
                    call = Names.Cs(m.ContainingType) + "." + Escape(m.Name) + "(gen_to_be_invoked" + (args.Length > 0 ? ", " + args : "")
                        + ExplicitDefaults(o, real) + ")";
                }
                else if (group.IsStatic)
                {
                    call = Names.Cs(m.ContainingType) + "." + Escape(m.Name) + TypeArguments(m, c) + "(" + Arguments(ps, real) + ExplicitDefaults(o, real) + ")";
                }
                else
                {
                    bool cast;
                    call = Receiver(type, o, real, c, out cast) + "." + Escape(m.Name) + TypeArguments(m, c) + "(" + Arguments(ps, real)
                        + ExplicitDefaults(o, real, cast) + ")";
                }
                w.Line((hasReturn ? "var gen_ret = " : "") + call + ";");
                int results = outNum + (hasReturn ? 1 : 0);
                if (results > 10) w.Line("global::XLua.Binding.BindingApi.EnsureStack(L, " + results + ");");
                if (hasReturn) w.Line(Push(m.ReturnType, "gen_ret", c) + ";");
                PushResults(w, ps, real, offset, c);
            }
            if (NeedUpdate(type, c) && !group.IsStatic) w.Line(Update(type, 1, "gen_to_be_invoked", c) + ";");
            w.Line("return " + (outNum + (hasReturn ? 1 : 0)) + ";");
        }

        static void Getter(Writer w, ClassInfo info, Accessor g, Compilation c)
        {
            var type = info.Type;
            Function(w, "_g_get_" + g.Name);
            Try(w);
            if (g.IsStatic && !JustLuaType(g.Type, c)) FindTranslatorLine(w);
            if (!g.IsStatic)
            {
                FindTranslatorAndSelf(w, type, c);
                w.Line(Push(g.Type, "gen_to_be_invoked." + Escape(g.Name), c) + ";");
            }
            else
            {
                w.Line(Push(g.Type, Names.Cs(type) + "." + Escape(g.Name), c) + ";");
            }
            Catch(w);
            w.Line("return 1;");
            w.Close();
        }

        static void Setter(Writer w, ClassInfo info, Accessor s, Compilation c)
        {
            var type = info.Type;
            bool isStruct = IsStruct(s.Type, c);
            Function(w, "_s_set_" + s.Name);
            Try(w);
            if (s.IsStatic && !JustLuaType(s.Type, c)) FindTranslatorLine(w);
            if ("inb".IndexOf(ArgumentKind(s.Type, c)) >= 0) CheckArguments(w, ArgumentKind(s.Type, c).ToString(), s.IsStatic ? 1 : 2, c);
            var values = s.IsStatic ? null : SelfAndValues(w, type, false, new List<ITypeSymbol> { s.Type }, c);
            if (values != null)
            {
                w.Line("gen_to_be_invoked." + Escape(s.Name) + " = " + values[0] + ";");
            }
            else if (!s.IsStatic)
            {
                FindTranslatorAndSelf(w, type, c);
                if (isStruct)
                {
                    w.Line(Cast(s.Type, 2, "gen_value", true, false, c) + ";");
                    w.Line("gen_to_be_invoked." + Escape(s.Name) + " = gen_value;");
                }
                else
                {
                    w.Line(Cast(s.Type, 2, "gen_to_be_invoked." + Escape(s.Name), false, false, c) + ";");
                }
                if (NeedUpdate(type, c)) w.Line(Update(type, 1, "gen_to_be_invoked", c) + ";");
            }
            else if (isStruct)
            {
                w.Line(Cast(s.Type, 1, "gen_value", true, false, c) + ";");
                w.Line(Names.Cs(type) + "." + Escape(s.Name) + " = gen_value;");
            }
            else
            {
                w.Line(Cast(s.Type, 1, Names.Cs(type) + "." + Escape(s.Name), false, false, c) + ";");
            }
            Catch(w);
            w.Line("return 0;");
            w.Close();
        }

        static void Event(Writer w, ClassInfo info, EventInfo e, Compilation c)
        {
            var type = info.Type;
            string target = e.IsStatic ? Names.Cs(type) : "gen_to_be_invoked";
            Function(w, "_e_" + e.Name);
            Try(w);
            if (e.IsStatic) FindTranslatorLine(w);
            else FindTranslatorAndSelf(w, type, c);
            ParamCount(w);
            int argument = e.IsStatic ? 2 : 3;
            w.Line(Cast(e.Type, argument, "gen_delegate", true, false, c) + ";");
            w.Open("if (gen_delegate == null)");
            w.Line("return global::XLua.Binding.BindingApi.HandlerExpected(L, " + Names.Literal("#" + argument + " need " + Display(e.Type) + "!")
                + ", " + Names.Literal(e.Name) + ", " + (e.IsStatic ? "true" : "false") + ");");
            w.Close();
            if (e.IsStatic)
            {
                if (e.CanAdd)
                {
                    w.Open("if (gen_param_count == 2 && " + LuaAPI + ".xlua_is_eq_str(L, 1, \"+\"))");
                    w.Line(target + "." + Escape(e.Name) + " += gen_delegate;").Line("return 0;");
                    w.Close();
                }
                if (e.CanRemove)
                {
                    w.Open("if (gen_param_count == 2 && " + LuaAPI + ".xlua_is_eq_str(L, 1, \"-\"))");
                    w.Line(target + "." + Escape(e.Name) + " -= gen_delegate;").Line("return 0;");
                    w.Close();
                }
                Catch(w);
                w.Line("return " + LuaAPI + ".luaL_error(L, " + Names.Literal("invalid arguments to " + Display(type) + "." + e.Name + "!") + ");");
            }
            else
            {
                // A struct's handler goes into the copy in gen_to_be_invoked: store it back
                // into the Lua value, as the field and property setters do.
                string update = NeedUpdate(type, c) ? Update(type, 1, "gen_to_be_invoked", c) + ";" : null;
                w.Open("if (gen_param_count == 3)");
                if (e.CanAdd)
                {
                    w.Open("if (" + LuaAPI + ".xlua_is_eq_str(L, 2, \"+\"))");
                    w.Line(target + "." + Escape(e.Name) + " += gen_delegate;");
                    if (update != null) w.Line(update);
                    w.Line("return 0;");
                    w.Close();
                }
                if (e.CanRemove)
                {
                    w.Open("if (" + LuaAPI + ".xlua_is_eq_str(L, 2, \"-\"))");
                    w.Line(target + "." + Escape(e.Name) + " -= gen_delegate;");
                    if (update != null) w.Line(update);
                    w.Line("return 0;");
                    w.Close();
                }
                w.Close();
                Catch(w);
                w.Line(LuaAPI + ".luaL_error(L, " + Names.Literal("invalid arguments to " + Display(type) + "." + e.Name + "!") + ");");
                w.Line("return 0;");
            }
            w.Close();
        }

        // ---- enum wrappers (LuaEnumWrap.tpl.txt) ----

        static TypeModel EnumModel(INamedTypeSymbol type, MemberContext ctx)
        {
            var c = ctx.Compilation;
            string luaName = Names.Clr(type);
            string cs = Names.Cs(type);
            string className = ClassName(luaName);
            var fields = type.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsStatic && f.DeclaredAccessibility == Accessibility.Public && !ctx.IsMemberBlackListed(f)).ToList();
            // Any [Obsolete] here, also outside Unity (LuaEnumWrap.tpl.txt IsObsolute).
            var toGen = fields.Where(f => !Names.IsObsolete(f, false)).ToList();
            bool listed = toGen.Count <= 20;
            // The extension methods of the enum, the only methods Lua calls on a value.
            var info = ctx.Build(type);
            var lazy = info.Lazy.Where(l => l.Index == "METHOD_IDX").ToList();
            var w = new Writer { Indent = 1, Gcm = ctx.Gcm };
            w.Line("// " + luaName);
            w.Open("internal static class " + className);
            w.Open("internal static void __Register(global::System.IntPtr L)");
            w.Line(FindTranslator);
            if (lazy.Count > 0) w.Line("global::System.Type type = typeof(" + cs + ");");
            w.Line(Utils + ".BeginObjectRegister(typeof(" + cs + "), L, translator, 0, " + (info.Methods.Count + lazy.Count) + ", 0, 0);");
            foreach (var m in info.Methods)
                w.Line(Utils + ".RegisterFunc(L, " + Utils + ".METHOD_IDX, " + Names.Literal(m.Name) + ", " + Member(w, "_m_" + m.Key) + ");");
            foreach (var l in lazy) LazyRegistration(w, l);
            w.Line(Utils + ".EndObjectRegister(typeof(" + cs + "), L, translator, null, null, null, null, null);");
            w.Line(Utils + ".BeginClassRegister(typeof(" + cs + "), L, null, " + (fields.Count + 1) + ", 0, 0);");
            if (listed)
            {
                foreach (var f in toGen)
                    w.Line(Utils + ".RegisterObject(L, translator, " + Utils + ".CLS_IDX, " + Names.Literal(f.Name) + ", " + cs + "." + Escape(f.Name) + ");");
            }
            else
            {
                w.Line(Utils + ".RegisterEnumType(L, typeof(" + cs + "));");
            }
            w.Line(Utils + ".RegisterFunc(L, " + Utils + ".CLS_IDX, \"__CastFrom\", " + Member(w, "__CastFrom") + ");");
            w.Line(Utils + ".EndClassRegister(typeof(" + cs + "), L, translator);");
            w.Close();

            Function(w, "__CastFrom");
            FindTranslatorLine(w);
            w.Line(LuaTypes + " lua_type = " + LuaAPI + ".lua_type(L, 1);");
            w.Open("if (lua_type == " + LuaTypes + ".LUA_TNUMBER)");
            // Lua's integer rule for the underlying type, which throws for a
            // float without an integer value (LuaEnumWrap.tpl.txt).
            Try(w);
            w.Line(Push(type, "(" + cs + ")" + IntegerArgCaster[Names.Clr(type.EnumUnderlyingType)] + "(L, 1)", c) + ";");
            Catch(w);
            w.Close();
            if (toGen.Count > 0)
            {
                w.Open("else if (lua_type == " + LuaTypes + ".LUA_TSTRING)");
                if (listed)
                {
                    bool first = true;
                    foreach (var f in toGen)
                    {
                        w.Open((first ? "" : "else ") + "if (" + LuaAPI + ".xlua_is_eq_str(L, 1, " + Names.Literal(f.Name) + "))");
                        w.Line(Push(type, cs + "." + Escape(f.Name), c) + ";");
                        w.Close();
                        first = false;
                    }
                    w.Open("else");
                    w.Line("return " + LuaAPI + ".luaL_error(L, " + Names.Literal("invalid string for " + Display(type) + "!") + ");");
                    w.Close();
                }
                else
                {
                    w.Line("try");
                    w.Line("{");
                    w.Indent++;
                    w.Line("translator.TranslateToEnumToTop(L, typeof(" + cs + "), 1);");
                    w.Indent--;
                    w.Line("}");
                    w.Line("catch (global::System.Exception e)");
                    w.Line("{");
                    w.Line("    return " + LuaAPI + ".luaL_error(L, \"cast to \" + typeof(" + cs + ") + \" exception:\" + global::XLua.Binding.BindingApi.ExceptionText(e));");
                    w.Line("}");
                }
                w.Close();
            }
            w.Open("else");
            w.Line("return " + LuaAPI + ".luaL_error(L, " + Names.Literal("invalid lua type for " + Display(type) + "! Expect number or string, got + ") + " + lua_type);");
            w.Close();
            w.Line("return 1;");
            w.Close();
            foreach (var m in info.Methods) Method(w, info, m, ctx);
            w.Close();

            var json = new Json();
            json.BeginObject();
            json.Key("type").Value(luaName);
            json.Key("kind").Value("enum");
            json.Key("fields").BeginArray();
            foreach (var f in toGen) json.Value(f.Name);
            json.EndArray();
            json.Key("fieldCount").Value(fields.Count);
            json.Key("registerEnumType").Value(!listed);
            if (info.Methods.Count > 0) MethodsManifest(json, info);
            if (lazy.Count > 0) LazyManifest(json, info);
            json.EndObject();

            // Utils.RegisterEnumType and TranslateToEnumToTop read the value names by reflection.
            string obfuz = listed || toGen.Count == 0 ? "" : LinkLine(type, EnumFields, "");
            return new TypeModel { LuaName = luaName, TypeofExpr = Names.Typeof(type), ClassName = className, Source = w.ToString(), Manifest = json.ToString(),
                Dropped = string.Join("\n", info.Dropped), ObfuzLines = obfuz, StructUses = StructUses(type, info) };
        }

        // ---- the manifest (section 2 row 12) ----

        // A method as the manifest lists it: Type::Name`arity(parameter types), and
        // the number of trailing default values the overload leaves out. A
        // constructed generic method is listed as its definition, but in the
        // type that declares it as wrapped: a member of List<int> is
        // List`1[System.Int32]::Add(System.Int32), as the legacy dump writes it
        // (Generator.cs surfaceSignature), not List`1[T]::Add(T).
        public static string Signature(IMethodSymbol m, int defaults)
        {
            var d = m.IsGenericMethod ? m.ConstructedFrom : m;
            string name = d.MethodKind == MethodKind.Constructor ? ".ctor" : d.Name;
            return Names.Clr(d.ContainingType) + "::" + name + (d.IsGenericMethod ? "`" + d.TypeParameters.Length : "")
                + "(" + string.Join(",", d.Parameters.Select(MemberContext.ParameterTypeName)) + ")" + (defaults > 0 ? " -" + defaults : "");
        }

        static void MethodsManifest(Json json, ClassInfo info)
        {
            json.Key("methods").BeginArray();
            foreach (var g in info.Methods.OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                json.BeginObject().Key("name").Value(g.Name).Key("static").Value(g.IsStatic).Key("overloads").BeginArray();
                foreach (var o in g.Overloads) json.Value(Signature(o.Method, o.DefaultCount));
                json.EndArray().EndObject();
            }
            json.EndArray();
        }

        static string ClassManifest(ClassInfo info, string luaName)
        {
            var json = new Json();
            json.BeginObject();
            json.Key("type").Value(luaName);
            json.Key("kind").Value("class");
            json.Key("constructors").BeginArray();
            foreach (var o in info.Constructors) json.Value(Signature(o.Method, o.DefaultCount));
            json.EndArray();
            MethodsManifest(json, info);
            json.Key("getters").BeginArray();
            foreach (var g in info.Getters.OrderBy(g => g.Name, StringComparer.Ordinal))
                json.Value(g.Name + (g.IsStatic ? " static" : "") + (g.ReadOnly ? " readonly" : ""));
            json.EndArray();
            json.Key("setters").BeginArray();
            foreach (var s in info.Setters.OrderBy(s => s.Name, StringComparer.Ordinal)) json.Value(s.Name + (s.IsStatic ? " static" : ""));
            json.EndArray();
            json.Key("operators").BeginArray();
            foreach (var op in info.Operators.OrderBy(o => o.Name, StringComparer.Ordinal))
            {
                json.BeginObject().Key("name").Value(op.Name).Key("overloads").BeginArray();
                foreach (var m in op.Overloads) json.Value(Signature(m, 0));
                json.EndArray().EndObject();
            }
            json.EndArray();
            json.Key("indexers").BeginArray();
            foreach (var m in info.Indexers) json.Value(Signature(m, 0));
            json.EndArray();
            json.Key("newindexers").BeginArray();
            foreach (var m in info.NewIndexers) json.Value(Signature(m, 0));
            json.EndArray();
            json.Key("events").BeginArray();
            foreach (var e in info.Events.OrderBy(e => e.Name, StringComparer.Ordinal))
                json.Value(e.Name + (e.IsStatic ? " static" : "") + (e.CanAdd ? " add" : "") + (e.CanRemove ? " remove" : ""));
            json.EndArray();
            LazyManifest(json, info);
            json.EndObject();
            return json.ToString();
        }

        static void LazyManifest(Json json, ClassInfo info)
        {
            json.Key("lazy").BeginArray();
            foreach (var l in info.Lazy.Where(l => l.Reason == null).OrderBy(l => l.Name, StringComparer.Ordinal).ThenBy(l => l.Index, StringComparer.Ordinal))
                json.Value(l.Index + " " + l.Name + " " + l.MemberType + (l.IsStatic ? " static" : ""));
            json.EndArray();
            // Members the legacy generator drops and this one leaves to reflection.
            json.Key("fallback").BeginArray();
            foreach (var l in info.Lazy.Where(l => l.Reason != null).OrderBy(l => l.Name, StringComparer.Ordinal).ThenBy(l => l.Index, StringComparer.Ordinal))
                json.Value(l.Index + " " + l.Name + " " + l.MemberType + (l.IsStatic ? " static" : ""));
            json.EndArray();
        }
    }

    // A small JSON writer: deterministic, no dependencies (netstandard2.0).
    internal sealed class Json
    {
        readonly StringBuilder sb = new StringBuilder();
        bool needComma;

        void Separator()
        {
            if (needComma) sb.Append(',');
            needComma = false;
        }

        public Json BeginObject() { Separator(); sb.Append('{'); return this; }
        public Json EndObject() { sb.Append('}'); needComma = true; return this; }
        public Json BeginArray() { Separator(); sb.Append('['); return this; }
        public Json EndArray() { sb.Append(']'); needComma = true; return this; }

        public Json Key(string key)
        {
            Separator();
            String(key);
            sb.Append(':');
            return this;
        }

        public Json Value(string value) { Separator(); String(value); needComma = true; return this; }
        public Json Value(bool value) { Separator(); sb.Append(value ? "true" : "false"); needComma = true; return this; }
        public Json Value(int value) { Separator(); sb.Append(value); needComma = true; return this; }

        public Json Raw(string json) { Separator(); sb.Append(json); needComma = true; return this; }

        void String(string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public override string ToString() { return sb.ToString(); }
    }
}
