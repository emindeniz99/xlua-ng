// GCOptimize (docs/design/source-generator.md, section 2 rows 6 to 8,
// milestone M4): push, get and update of structs and enums without boxing, the
// pack and unpack of struct fields with the float grouping, the readers of
// table-optimised types and the array accessors. The C# is that of the legacy
// templates LuaWrapPusher.tpl.txt and PackUnpack.tpl.txt, the selection that of
// Generator.cs (GenWrapPusher, GenPackUnpack, getXluaTypeInfo, SizeOf), in two
// internal static classes, Structs and PackUnpack, of the assembly's generated
// namespace. Registration goes through AssemblyBindings.Struct and Caster,
// one Ops_ method per type; the per-LuaEnv type ids and enum caches through
// the slots of BindingApi.AllocateSlot, TypeId and EnumCacheRef.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.CodeAnalysis;

namespace XLua.SourceGenerator
{
    // A struct field or an [AdditionalProperties] property (Generator.cs XluaFieldInfo).
    internal sealed class StructField
    {
        public string Name;
        public ITypeSymbol Type;
        public bool IsField;
        public int Size;
    }

    // A GCOptimize type or a [LuaCallCSharp] enum (Generator.cs purevaluetypes,
    // tableoptimzetypes and the PackUnpack type infos).
    internal sealed class StructType
    {
        public INamedTypeSymbol Type;
        public string Clr;
        public string Id;            // the suffix of the generated member names
        public int Flag;             // OptimizeFlag: 0 Default, 1 PackAsTable
        public bool IsEnum;
        public int Size;             // SizeOf, -1 when not packable
        public List<StructField> Fields;
        public List<List<StructField>> Groups;   // float fields packed together, or null
        public bool IsRoot;          // configured (not only a nested field type): has the table reader
        public bool Bytes;           // copied as a block of bytes (BindingApi.StructBytes): Size is -1, but it is pushed as a packed one
        public bool Unaligned;       // [StructLayout] may put a field where its type is not aligned (HasOwnLayout)
        public bool GamesProperties; // packing calls a property that is not Unity's, here or in a struct inside
        public string FromTable;     // with Bytes: why generated code cannot fill it from a table, or null
        public bool Own;             // configured by this assembly (or a [LuaCallCSharp] enum): always written and registered
    }

    // What the GCOptimize configuration of a compilation selects.
    internal sealed class StructSet
    {
        public static readonly StructSet Empty = new StructSet();

        public readonly List<StructType> Values = new List<StructType>();   // pushed as userdata or table (purevaluetypes)
        public readonly List<StructType> Tables = new List<StructType>();   // read from tables only (tableoptimzetypes)
        public readonly List<StructType> Packed = new List<StructType>();   // Pack/UnPack overloads, with nested struct types
        public readonly HashSet<string> Pushed = new HashSet<string>();     // wrappers push and update through Structs (genPushAndUpdateTypes)
        public readonly Dictionary<string, StructType> Getters = new Dictionary<string, StructType>();   // wrappers read through Structs (StructGetName)
        public readonly List<string> NotPackable = new List<string>();       // XLSG010: "type|reason" of the GCOptimize types that are not packed
        public readonly List<string> Boxed = new List<string>();             // XLSG015: "CLR name|C# name" of the [LuaCallCSharp] structs that could be packed
        public string Fingerprint = "";

        public StructSet Copy()
        {
            var copy = new StructSet { Fingerprint = Fingerprint };
            copy.Values.AddRange(Values);
            copy.Tables.AddRange(Tables);
            copy.Packed.AddRange(Packed);
            copy.Pushed.UnionWith(Pushed);
            foreach (var kv in Getters) copy.Getters.Add(kv.Key, kv.Value);
            copy.NotPackable.AddRange(NotPackable);
            copy.Boxed.AddRange(Boxed);
            return copy;
        }

        public StructType PushedType(ITypeSymbol t)
        {
            StructType s;
            return Getters.TryGetValue(Names.Clr(t), out s) && Pushed.Contains(s.Clr) ? s : null;
        }

        public StructType GetterOf(ITypeSymbol t)
        {
            StructType s;
            return Getters.TryGetValue(Names.Clr(t), out s) ? s : null;
        }
    }

    internal static partial class Wrappers
    {
        // The StructSet of the compilation the wrappers are written for; Push,
        // Cast, Update and Self read it.
        static readonly ConditionalWeakTable<Compilation, StructSet> structSets = new ConditionalWeakTable<Compilation, StructSet>();

        static StructSet StructsOf(Compilation c)
        {
            StructSet set;
            return structSets.TryGetValue(c, out set) ? set : StructSet.Empty;
        }

        static readonly Dictionary<SpecialType, int> PrimitiveSize = new Dictionary<SpecialType, int>
        {
            { SpecialType.System_Byte, 1 }, { SpecialType.System_SByte, 1 }, { SpecialType.System_Int16, 2 }, { SpecialType.System_UInt16, 2 },
            { SpecialType.System_Int32, 4 }, { SpecialType.System_UInt32, 4 }, { SpecialType.System_Int64, 8 }, { SpecialType.System_UInt64, 8 },
            { SpecialType.System_Single, 4 }, { SpecialType.System_Double, 8 }, { SpecialType.System_Decimal, 16 },
            // Generator.cs type_size: IntPtr and UIntPtr take eight bytes on every platform.
            { SpecialType.System_Boolean, 1 }, { SpecialType.System_Char, 2 }, { SpecialType.System_IntPtr, 8 }, { SpecialType.System_UIntPtr, 8 },
        };

        sealed class GcConfig
        {
            public readonly List<KeyValuePair<INamedTypeSymbol, int>> Types = new List<KeyValuePair<INamedTypeSymbol, int>>();
            public readonly HashSet<string> Seen = new HashSet<string>();
            public readonly HashSet<string> Own = new HashSet<string>();
            public readonly Dictionary<string, HashSet<string>> Additional = new Dictionary<string, HashSet<string>>();
            public readonly Dictionary<string, int> Sizes = new Dictionary<string, int>();
            public readonly HashSet<string> AsTables = new HashSet<string>();   // OptimizeFlag.PackAsTable
            public readonly Compilation Compilation;
            public readonly bool Hotfix;   // HOTFIX_ENABLE

            public GcConfig(Compilation compilation)
            {
                Compilation = compilation;
                Hotfix = compilation.SyntaxTrees.FirstOrDefault()?.Options is Microsoft.CodeAnalysis.CSharp.CSharpParseOptions o
                    && o.PreprocessorSymbolNames.Contains("HOTFIX_ENABLE");
            }

            public void Add(ITypeSymbol t, int flag)
            {
                var named = t as INamedTypeSymbol;
                if (named == null || Names.IsOpen(named) || !Names.IsPublic(named) || IsLongEnum(named) || !Seen.Add(Names.Clr(named))) return;
                Types.Add(new KeyValuePair<INamedTypeSymbol, int>(named, flag));
                if (flag == 1) AsTables.Add(Names.Clr(named));
            }

            public void AddProperties(ITypeSymbol t, IEnumerable<string> names)
            {
                string key = Names.Clr(t);
                HashSet<string> set;
                if (!Additional.TryGetValue(key, out set)) Additional.Add(key, set = new HashSet<string>());
                set.UnionWith(names);
            }
        }

        // An enum whose values need 64 bits. The generated pushers keep an enum
        // value as an int (CopyByValue, the enum cache's key), so these go through
        // ObjectTranslator's general Push and Get, which box them.
        static bool IsLongEnum(INamedTypeSymbol t)
        {
            var underlying = t.EnumUnderlyingType;
            return underlying != null && (underlying.SpecialType == SpecialType.System_Int64 || underlying.SpecialType == SpecialType.System_UInt64);
        }

        static bool IsXLuaAttribute(AttributeData a, string name)
        {
            return a.AttributeClass != null && a.AttributeClass.ToDisplayString() == "XLua." + name;
        }

        // Generator.cs isDefined(prop, AdditionalPropertiesAttribute) or the
        // configured names of the type.
        static bool IsAdditional(IPropertySymbol p, GcConfig cfg)
        {
            HashSet<string> names;
            if (cfg.Additional.TryGetValue(Names.Clr(p.ContainingType), out names) && names.Contains(p.Name)) return true;
            return p.GetAttributes().Any(a => IsXLuaAttribute(a, "AdditionalPropertiesAttribute"));
        }

        static IEnumerable<IFieldSymbol> PublicFields(ITypeSymbol t)
        {
            return t.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic && !f.IsConst && f.DeclaredAccessibility == Accessibility.Public);
        }

        // The fields a table sets: also the inherited ones of a class, hidden or
        // not, as reflection fills it.
        static IEnumerable<IFieldSymbol> TableFields(ITypeSymbol t)
        {
            for (var b = t; b != null; b = b.BaseType)
            {
                foreach (var f in PublicFields(b)) yield return f;
            }
        }

        static IEnumerable<IPropertySymbol> AdditionalProperties(ITypeSymbol t, GcConfig cfg)
        {
            return t.GetMembers().OfType<IPropertySymbol>().Where(p => !p.IsStatic && !p.IsIndexer && p.DeclaredAccessibility == Accessibility.Public
                && IsAdditional(p, cfg));
        }

        // CopyByValue.IsStruct: a value type that is neither an enum nor primitive.
        static bool IsCopyStruct(ITypeSymbol t)
        {
            return t.IsValueType && t.TypeKind != TypeKind.Enum && t.TypeKind != TypeKind.TypeParameter && !MemberContext.IsPrimitive(t);
        }

        // Why generated C# cannot fill the type field by field, or null: it writes
        // `new T()` and assignments. Such a type is pushed boxed and read from
        // tables as one without GCOptimize, by reflection, which can do both.
        static string Unassignable(ITypeSymbol t, GcConfig cfg)
        {
            if (!t.IsValueType && (t.IsAbstract || !(t is INamedTypeSymbol n)
                || !n.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public)))
                return "has no public constructor without parameters";
            foreach (var f in TableFields(t))
            {
                if (f.IsReadOnly) return "has the readonly field '" + f.Name + "'";
                if (MemberContext.IsUnsupported(f.Type)) return "has the pointer field '" + f.Name + "'";
            }
            foreach (var p in AdditionalProperties(t, cfg))
            {
                if (p.GetMethod == null || p.GetMethod.DeclaredAccessibility != Accessibility.Public
                    || p.SetMethod == null || p.SetMethod.DeclaredAccessibility != Accessibility.Public || p.SetMethod.IsInitOnly)
                    return "has the [AdditionalProperties] property '" + p.Name + "' without a public get and set accessor";
            }
            return null;
        }

        // The state of a struct that Pack and UnPack do not carry, or null: they
        // read and write its public fields and [AdditionalProperties], so the
        // value of any other field would be lost on the way through Lua (an
        // auto-property, a record struct, DateTime, int?). A field is carried
        // when it is the storage of an additional property: of an auto-property, or
        // by its name and type (UnityEngine.Ray keeps m_Origin and m_Direction and
        // has the properties origin and direction); or when public fields overlap
        // it in an explicit layout (Color32's `rgba` over r, g, b and a).
        static string HiddenState(ITypeSymbol t, GcConfig cfg)
        {
            const string unnamedState = "keeps its value in fields that are not public, which packing would lose";
            // Roslyn does not read the private fields of the types it knows by
            // name from metadata.
            if (t.SpecialType != SpecialType.None && t.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T)
                return unnamedState;
            var hidden = t.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic && !f.IsConst && f.DeclaredAccessibility != Accessibility.Public).ToList();
            if (hidden.Count == 0) return null;
            var additional = AdditionalProperties(t, cfg).ToList();
            hidden.RemoveAll(f => additional.Any(p => AutoProperty(f) != null ? p.Name == AutoProperty(f)
                : SymbolEqualityComparer.Default.Equals(p.Type, f.Type) && BareName(p.Name) == BareName(f.Name)));
            hidden.RemoveAll(f => IsOverlapped(f, t, cfg));
            if (hidden.Count == 0) return null;
            // The framework's reference assemblies stand _dummyPrimitive for private fields.
            if (hidden[0].Name.StartsWith("_dummy")) return unnamedState;
            string property = AutoProperty(hidden[0]);
            return property != null
                ? "keeps the property '" + property + "' in a field that is not public, which packing would lose (mark the property [AdditionalProperties] if it has a public get and set accessor)"
                : "has the field '" + hidden[0].Name + "', which is not public, so packing would lose it";
        }

        // Origin, origin, _origin and m_Origin are one name.
        static string BareName(string name)
        {
            string bare = (name.StartsWith("m_") ? name.Substring(2) : name).TrimStart('_');
            return bare.Length == 0 ? name : char.ToLowerInvariant(bare[0]) + bare.Substring(1);
        }

        // The auto-property that f stores, by name, or null; a field from
        // metadata shows it only in its own name.
        static string AutoProperty(IFieldSymbol f)
        {
            if (f.AssociatedSymbol is IPropertySymbol p) return p.Name;
            return f.Name.StartsWith("<") && f.Name.EndsWith(">k__BackingField") ? f.Name.Substring(1, f.Name.IndexOf('>') - 1) : null;
        }

        // Whether public fields cover every byte of f in an explicit layout.
        static bool IsOverlapped(IFieldSymbol f, ITypeSymbol t, GcConfig cfg)
        {
            int start = FieldOffset(f, cfg), size = SizeOf(f.Type, cfg);
            if (start < 0 || size < 0) return false;
            var covered = new HashSet<int>();
            foreach (var p in PublicFields(t))
            {
                int at = FieldOffset(p, cfg), n = SizeOf(p.Type, cfg);
                for (int i = 0; at >= 0 && i < n; i++) covered.Add(at + i);
            }
            return Enumerable.Range(start, size).All(covered.Contains);
        }

        static bool HasGamesProperties(ITypeSymbol t, GcConfig cfg)
        {
            if (!IsCopyStruct(t) || SizeOf(t, cfg) == -1) return false;
            return !IsUnitys(t) && AdditionalProperties(t, cfg).Any()
                || PublicFields(t).Any(f => HasGamesProperties(f.Type, cfg)) || AdditionalProperties(t, cfg).Any(p => HasGamesProperties(p.Type, cfg));
        }

        // A struct with an explicit layout, or a Pack below 8. Its fields may not be
        // where their types want them, and IL2CPP passes `out s.Field` as the address
        // of a plain double, which ARMv7 cannot write there (a bus error). So UnPack
        // reads such a field into a local, whose assignment the C++ compiler does right.
        static bool HasOwnLayout(INamedTypeSymbol t, GcConfig cfg)
        {
            foreach (var a in t.GetAttributes())
            {
                if (a.AttributeClass == null || a.AttributeClass.ToDisplayString() != "System.Runtime.InteropServices.StructLayoutAttribute"
                    || a.ConstructorArguments.Length != 1) continue;
                var pack = a.NamedArguments.FirstOrDefault(x => x.Key == "Pack").Value.Value;
                // LayoutKind.Explicit, as an int or, by the other constructor, a short.
                return Convert.ToInt32(a.ConstructorArguments[0].Value) == 2 || pack is int n && n > 0 && n < 8;
            }
            var definition = t.OriginalDefinition;
            if (definition.DeclaringSyntaxReferences.Length > 0 || t.ContainingAssembly == null || definition.MetadataToken == 0) return false;
            try
            {
                var metadata = (cfg.Compilation.GetMetadataReference(t.ContainingAssembly) as PortableExecutableReference)?.GetMetadata() as AssemblyMetadata;
                if (metadata == null) return false;
                var type = metadata.GetModules()[0].GetMetadataReader().GetTypeDefinition((TypeDefinitionHandle)MetadataTokens.Handle(definition.MetadataToken));
                int packing = type.GetLayout().PackingSize;
                return (type.Attributes & System.Reflection.TypeAttributes.LayoutMask) == System.Reflection.TypeAttributes.ExplicitLayout || packing > 0 && packing < 8;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // [FieldOffset], or -1. In metadata it is no attribute but the field
        // layout table, which Roslyn's symbols do not show.
        static int FieldOffset(IFieldSymbol f, GcConfig cfg)
        {
            foreach (var a in f.GetAttributes())
            {
                if (a.AttributeClass != null && a.AttributeClass.ToDisplayString() == "System.Runtime.InteropServices.FieldOffsetAttribute"
                    && a.ConstructorArguments.Length == 1 && a.ConstructorArguments[0].Value is int offset) return offset;
            }
            var assembly = f.ContainingAssembly;
            if (assembly == null || f.OriginalDefinition.MetadataToken == 0) return -1;
            try
            {
                var metadata = (cfg.Compilation.GetMetadataReference(assembly) as PortableExecutableReference)?.GetMetadata() as AssemblyMetadata;
                if (metadata == null) return -1;
                var reader = metadata.GetModules()[0].GetMetadataReader();
                return reader.GetFieldDefinition((FieldDefinitionHandle)MetadataTokens.Handle(f.OriginalDefinition.MetadataToken)).GetOffset();
            }
            catch (Exception)
            {
                return -1;
            }
        }

        // A hotfix can replace the accessors of a game's struct. To call the patch C#
        // passes it the struct, and packing that calls the accessor again, without
        // end. Such a struct goes to Lua as bytes, which calls no accessor. (A
        // PackAsTable one stays a table, which Lua sees: its packed properties
        // cannot be patched.)
        static bool PropertiesCanBePatched(ITypeSymbol t, GcConfig cfg)
        {
            return cfg.Hotfix && !IsUnitys(t) && !cfg.AsTables.Contains(Names.Clr(t)) && AdditionalProperties(t, cfg).Any();
        }

        static bool IsUnitys(ITypeSymbol t)
        {
            string space = t.ContainingNamespace == null ? "" : t.ContainingNamespace.ToDisplayString();
            return space == "UnityEngine" || space.StartsWith("UnityEngine.");
        }

        // Generator.cs SizeOf: the packed size, or -1 when a field is not a
        // primitive, decimal or packable struct, or a field that is not public
        // would be lost (HiddenState).
        static int SizeOf(ITypeSymbol t, GcConfig cfg)
        {
            int size;
            if (PrimitiveSize.TryGetValue(t.SpecialType, out size)) return size;
            if (!IsCopyStruct(t) || Unassignable(t, cfg) != null) return -1;
            string key = Names.Clr(t);
            if (cfg.Sizes.TryGetValue(key, out size)) return size;
            cfg.Sizes[key] = -1; // a struct cannot contain itself; this also ends cycles
            if (HiddenState(t, cfg) != null || PropertiesCanBePatched(t, cfg)) return -1;
            size = 0;
            foreach (var f in PublicFields(t))
            {
                int s = SizeOf(f.Type, cfg);
                if (s == -1) return -1;
                size += s;
            }
            foreach (var p in AdditionalProperties(t, cfg))
            {
                int s = SizeOf(p.Type, cfg);
                if (s == -1) return -1;
                size += s;
            }
            cfg.Sizes[key] = size;
            return size;
        }

        // Generator.cs getXluaTypeInfo: the fields, the [AdditionalProperties]
        // properties, and groups of up to six floats when every one is a float.
        static StructType Describe(INamedTypeSymbol t, int flag, GcConfig cfg)
        {
            var fields = PublicFields(t).Select(f => new StructField { Name = f.Name, Type = f.Type, IsField = true, Size = SizeOf(f.Type, cfg) })
                .Concat(AdditionalProperties(t, cfg).Select(p => new StructField { Name = p.Name, Type = p.Type, IsField = false, Size = SizeOf(p.Type, cfg) }))
                .ToList();
            List<List<StructField>> groups = null;
            if (fields.Count > 1 && fields.All(f => f.Type.SpecialType == SpecialType.System_Single))
            {
                groups = new List<List<StructField>>();
                for (int i = 0; i < fields.Count; i += 6) groups.Add(fields.Skip(i).Take(6).ToList());
            }
            string clr = Names.Clr(t);
            return new StructType
            {
                Type = t, Clr = clr, Id = ClassName(clr).Substring(2), Flag = flag, IsEnum = t.TypeKind == TypeKind.Enum,
                Size = t.TypeKind == TypeKind.Enum ? 4 : SizeOf(t, cfg), Fields = fields, Groups = groups,
                Unaligned = t.TypeKind != TypeKind.Enum && HasOwnLayout(t, cfg),
                GamesProperties = HasGamesProperties(t, cfg),
            };
        }

        // Why a struct whose public fields hold its whole value is not packed.
        static string NotPacked(StructType s)
        {
            var f = s.Fields.First(x => x.Size == -1);
            return "has the public " + (f.IsField ? "field" : "property") + " '" + f.Name + "' of type " + Names.Clr(f.Type)
                + ", which is not a primitive, decimal or packable struct";
        }

        // The XLua runtime and the assemblies that reference it: only those can
        // carry xLua configuration attributes.
        static IEnumerable<IAssemblySymbol> ConfiguredReferences(Compilation compilation)
        {
            var api = compilation.GetTypeByMetadataName("XLua.Binding.BindingApi");
            if (api == null) yield break;
            var runtime = api.ContainingAssembly;
            foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                if (SymbolEqualityComparer.Default.Equals(assembly, runtime)
                    || assembly.Modules.Any(m => m.ReferencedAssemblySymbols.Any(r => SymbolEqualityComparer.Default.Equals(r, runtime))))
                {
                    yield return assembly;
                }
            }
        }

        static IEnumerable<INamedTypeSymbol> PublicTypes(INamespaceSymbol ns)
        {
            foreach (var t in ns.GetTypeMembers())
            {
                foreach (var x in WithNested(t)) yield return x;
            }
            foreach (var n in ns.GetNamespaceMembers())
            {
                foreach (var x in PublicTypes(n)) yield return x;
            }
        }

        static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol t)
        {
            if (t.DeclaredAccessibility != Accessibility.Public) yield break;
            yield return t;
            foreach (var n in t.GetTypeMembers())
            {
                foreach (var x in WithNested(n)) yield return x;
            }
        }

        // Generator.cs GetGenConfig for GCOptimize and AdditionalProperties, plus
        // the [LuaCallCSharp] enums (Generator.cs Gen and SetGenPushAndUpdateTypes).
        // The configuration of this assembly comes first, then that of the
        // referenced assemblies that can configure xLua (their assembly-level
        // attributes, such as xLua's own UnityEngine defaults, and [GCOptimize]
        // on their public types): a struct they configure is pushed without
        // boxing here too, through this assembly's own helpers, as the legacy
        // generator, which sees every assembly, does.
        static StructSet BuildStructs(Compilation compilation, EquatableArray<ConfigEntry> entries, Dictionary<string, ITypeSymbol> typed,
            List<INamedTypeSymbol> luaCallCSharp, MemberContext ctx)
        {
            var cfg = new GcConfig(compilation);
            Func<string, ITypeSymbol> resolve = name =>
            {
                ITypeSymbol symbol;
                return typed.TryGetValue(name, out symbol) ? symbol : compilation.GetTypeByMetadataName(name);
            };
            foreach (var e in entries.Where(x => x.Kind == ConfigKind.AdditionalProperties && x.Problem == TypeProblem.None && x.LuaName != null && !string.IsNullOrEmpty(x.Names)))
            {
                var t = resolve(e.LuaName);
                if (t != null) cfg.AddProperties(t, e.Names.Split('|'));
            }
            var references = ConfiguredReferences(compilation).ToList();
            foreach (var assembly in references)
            {
                foreach (var a in assembly.GetAttributes().Where(a => IsXLuaAttribute(a, "AdditionalPropertiesAttribute")))
                {
                    var args = a.ConstructorArguments;
                    if (args.Length > 1 && args[0].Value is ITypeSymbol t && args[1].Kind == TypedConstantKind.Array)
                        cfg.AddProperties(t, args[1].Values.Select(v => v.Value as string).Where(v => v != null));
                }
            }
            foreach (var e in entries.Where(x => x.Kind == ConfigKind.GCOptimize && x.Problem == TypeProblem.None && x.LuaName != null)
                .OrderBy(x => x.Path ?? "", StringComparer.Ordinal).ThenBy(x => x.Span.Start))
            {
                var t = resolve(e.LuaName);
                if (t != null && !Names.IsObsolete(t, ctx.ObsoleteErrorsOnly))
                {
                    cfg.Add(t, e.Flags);
                    cfg.Own.Add(Names.Clr(t));
                }
            }
            foreach (var assembly in references)
            {
                foreach (var a in assembly.GetAttributes().Where(a => IsXLuaAttribute(a, "GCOptimizeAttribute")))
                {
                    // [assembly: GCOptimize(typeof(T), flags)] and [assembly: GCOptimize(flags, typeof(A), typeof(B)...)].
                    int flags = Config.FlagsOf(a.ConstructorArguments);
                    foreach (var t in Config.ConfiguredTypes(a))
                    {
                        if (!Names.IsObsolete(t, ctx.ObsoleteErrorsOnly)) cfg.Add(t, flags);
                    }
                }
                foreach (var t in PublicTypes(assembly.GlobalNamespace))
                {
                    var a = t.GetAttributes().FirstOrDefault(x => IsXLuaAttribute(x, "GCOptimizeAttribute"));
                    if (a == null || Names.IsObsolete(t, ctx.ObsoleteErrorsOnly)) continue;
                    cfg.Add(t, Config.FlagsOf(a.ConstructorArguments));
                }
            }

            var set = new StructSet();
            var gc = cfg.Types.Select(kv => Describe(kv.Key, kv.Value, cfg)).ToList();
            var enums = luaCallCSharp.Where(t => t.TypeKind == TypeKind.Enum && !IsLongEnum(t)).Select(t => Describe(t, 0, cfg)).ToList();
            foreach (var s in gc) s.Own = cfg.Own.Contains(s.Clr);
            foreach (var s in enums) s.Own = true;
            var all = new List<StructType>();
            bool canCopyBytes = !compilation.GetTypeByMetadataName("XLua.Binding.BindingApi").GetTypeMembers("StructBytes").IsEmpty;
            var seen = new HashSet<string>();
            foreach (var s in gc.Concat(enums))
            {
                // Primitives, decimal and T? have their own pushers.
                if (MemberContext.IsPrimitive(s.Type) || s.Type.SpecialType == SpecialType.System_Decimal
                    || s.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T || !seen.Add(s.Clr)) continue;
                bool refStruct = MemberContext.IsUnsupported(s.Type);
                string why = s.IsEnum ? null : refStruct ? "is a ref struct, which cannot cross the bridge" : Unassignable(s.Type, cfg);
                // No public field that generated code could fill from a table.
                if (why == null && IsCopyStruct(s.Type) && s.Fields.Count == 0) why = HiddenState(s.Type, cfg);
                // What C# cannot copy field by field it can copy as a whole, unless
                // something in it is a reference.
                if (s.Size == -1 && !refStruct && s.Flag == 0 && IsCopyStruct(s.Type) && canCopyBytes && s.Type.IsUnmanagedType)
                {
                    s.Bytes = true;
                    s.FromTable = why ?? (s.Fields.Count == 0 ? "has no public field" : null);
                    why = null;
                }
                if (why == null) all.Add(s);
                else if (s.Own) set.NotPackable.Add(s.Clr + "|" + why + (refStruct ? "" : "; it is pushed boxed, and Lua tables convert to it through reflection"));
            }
            // genPushAndUpdateTypes: the packable GCOptimize types and the [LuaCallCSharp] enums.
            foreach (var s in all.Where(s => !s.IsEnum && (s.Size != -1 || s.Bytes))) set.Pushed.Add(s.Clr);
            foreach (var s in enums) set.Pushed.Add(s.Clr);
            foreach (var s in all.OrderBy(s => s.Clr, StringComparer.Ordinal))
            {
                if (s.IsEnum || s.Size != -1 || s.Bytes)
                {
                    // A GCOptimize enum that is not [LuaCallCSharp] gets registered
                    // pushers, but wrappers box it (StructGetName).
                    set.Values.Add(s);
                    if (set.Pushed.Contains(s.Clr)) set.Getters[s.Clr] = s;
                }
                else
                {
                    set.Tables.Add(s);
                    set.Getters[s.Clr] = s;
                    if (s.Type.IsValueType && s.Own)
                        set.NotPackable.Add(s.Clr + "|" + (HiddenState(s.Type, cfg) ?? NotPacked(s)) + "; Lua tables convert to it field by field, but it is pushed boxed");
                }
            }

            // XLSG015: structs Lua gets boxed for want of [GCOptimize], here or in a reference.
            foreach (var t in luaCallCSharp.Where(t => IsCopyStruct(t) && !cfg.Seen.Contains(Names.Clr(t))
                && t.SpecialType != SpecialType.System_Decimal && t.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T))
            {
                int size = SizeOf(t, cfg);
                if (size > 0 || size == -1 && canCopyBytes && !MemberContext.IsUnsupported(t) && t.IsUnmanagedType)
                    set.Boxed.Add(Names.Clr(t) + "|" + t.ToDisplayString());
            }

            // Generator.cs GenPackUnpack: the packable GCOptimize structs and the
            // struct types of their fields (AllSubStruct).
            var packed = new Dictionary<string, StructType>();
            var order = new List<string>();
            Action<ITypeSymbol> walk = null;
            walk = t =>
            {
                if (MemberContext.IsPrimitive(t) || t.SpecialType == SpecialType.System_Decimal || !(t is INamedTypeSymbol n)) return;
                string clr = Names.Clr(t);
                if (packed.ContainsKey(clr)) return;
                var info = Describe(n, 0, cfg);
                packed.Add(clr, info);
                order.Add(clr);
                foreach (var f in info.Fields) walk(f.Type);
            };
            var roots = new HashSet<string>();
            foreach (var s in all.Where(s => !s.IsEnum && s.Size != -1))
            {
                roots.Add(s.Clr);
                walk(s.Type);
            }
            foreach (var s in all.Where(s => s.Bytes))
            {
                roots.Add(s.Clr);
                packed.Add(s.Clr, s);
                order.Add(s.Clr);
            }
            foreach (var clr in order.OrderBy(x => x, StringComparer.Ordinal))
            {
                packed[clr].IsRoot = roots.Contains(clr);
                set.Packed.Add(packed[clr]);
            }

            var fp = new StringBuilder();
            foreach (var s in set.Values)
            {
                fp.Append("|v").Append(s.Clr).Append(set.Pushed.Contains(s.Clr) ? "+" : "-");
                // NativeFields writes these into the model of the struct's own wrapper; for a
                // struct of a reference they can change without the struct (AdditionalProperties).
                fp.Append(s.Flag).Append(s.Bytes ? "b" : "").Append(s.GamesProperties ? "g" : "").Append(':').Append(s.Size);
                foreach (var f in s.Fields) fp.Append(f.IsField ? ',' : ';').Append(f.Name).Append('=').Append(f.Size);
            }
            foreach (var s in set.Tables) fp.Append("|t").Append(s.Clr);
            set.Fingerprint = fp.ToString();
            return set;
        }

        // ---- Structs: push, get, update (LuaWrapPusher.tpl.txt) ----

        const string Api = "global::XLua.Binding.BindingApi";

        static string StructsSource(StructSet set, Compilation c)
        {
            var w = new Writer { Indent = 2 };
            foreach (var s in set.Values) w.Line("static readonly int s_" + s.Id + " = " + Api + ".AllocateSlot(typeof(" + Names.Typeof(s.Type) + "));");
            foreach (var s in set.Values) ValuePushers(w, s, c);
            foreach (var s in set.Tables) TableReader(w, s, c);
            foreach (var s in set.Values) Ops(w, s, true);
            foreach (var s in set.Tables) Ops(w, s, false);
            return w.ToString();
        }

        // What AssemblyBindings.Struct (pushed types) and Caster (types Lua
        // passes as tables) register, in one method per type (XLua.Binding's
        // StructOps): the boxed push, get and update, the array element
        // access, and the typed delegates of ObjectTranslator.PushByType and
        // Get<T>. xLua then has no generic code per type, which IL2CPP would
        // compile for each value type with its delegate types, as for the
        // Struct<T>, Caster<T> and ArrayAccessor<T> of binding API version 1;
        // each case does what the delegates those registered did. Value_ and
        // Push_ (an extension method) are the typed delegates' targets,
        // closed over the translator without a closure class.
        static void Ops(Writer w, StructType s, bool value)
        {
            string cs = Names.Cs(s.Type);
            const string Op = "global::XLua.Binding.StructOp.";
            if (value)
            {
                w.Line();
                w.Open("static " + cs + " Value_" + s.Id + "(this global::XLua.ObjectTranslator translator, global::System.IntPtr L, int index)");
                w.Line(cs + " val;");
                // ObjectTranslator.Get<T> reads results (result: true, Q35).
                w.Line("Get_" + s.Id + "(translator, L, index, out val, true);");
                w.Line("return val;");
                w.Close();
            }
            w.Line();
            w.Open("internal static object Ops_" + s.Id + "(int op, global::XLua.ObjectTranslator translator, global::System.IntPtr L, int index, object value, int arrayIndex)");
            w.Open("switch (op)");
            if (value)
            {
                w.Line("case " + Op + "Push:");
                w.Line("    Push_" + s.Id + "(translator, L, (" + cs + ")value);");
                w.Line("    return null;");
            }
            w.Line("case " + Op + "Get:");
            w.Line("{");
            w.Indent++;
            w.Line(cs + " val;");
            // The custom get and the caster of GetObject, which reads results
            // too (Q35); arguments are checked before it (ObjectCasters.GetArgCaster).
            w.Line("Get_" + s.Id + "(translator, L, index, out val, true);");
            w.Line("return val;");
            w.Close();
            if (value)
            {
                w.Line("case " + Op + "Update:");
                w.Line("    Update_" + s.Id + "(translator, L, index, (" + cs + ")value);");
                w.Line("    return null;");
                w.Line("case " + Op + "ArrayGet:");
                w.Line("    Push_" + s.Id + "(translator, L, ((" + cs + "[])value)[arrayIndex]);");
                w.Line("    return null;");
            }
            w.Line("case " + Op + "ArraySet:");
            w.Line("    Get_" + s.Id + "(translator, L, index, out ((" + cs + "[])value)[arrayIndex]);");
            w.Line("    return null;");
            if (value)
            {
                w.Line("case " + Op + "PushDelegate:");
                w.Line("    return new global::System.Action<global::System.IntPtr, " + cs + ">(translator.Push_" + s.Id + ");");
                w.Line("case " + Op + "GetDelegate:");
                w.Line("    return new global::System.Func<global::System.IntPtr, int, " + cs + ">(translator.Value_" + s.Id + ");");
            }
            w.Line("default:");
            w.Line("    return null;");
            w.Close();
            w.Close();
        }

        static void ValuePushers(Writer w, StructType s, Compilation c)
        {
            string cs = Names.Cs(s.Type);
            string slot = "s_" + s.Id;
            // The type as the errors name it; BindingApi builds the messages.
            string name = Names.Literal(Display(s.Type));
            string pack = s.IsEnum ? "global::XLua.CopyByValue" : "PackUnpack";
            string value = s.IsEnum ? "(int)val" : "val";
            bool table = !s.IsEnum && s.Flag == 1;

            w.Line();
            w.Open("internal static void Push_" + s.Id + "(this global::XLua.ObjectTranslator translator, global::System.IntPtr L, " + cs + " val)");
            w.Line("int type_id = " + Api + ".TypeId(translator, L, " + slot + ");");
            if (s.IsEnum)
            {
                w.Line("int enum_ref = " + Api + ".EnumCacheRef(translator, L, " + slot + ");");
                w.Open("if (" + LuaAPI + ".xlua_tryget_cachedud(L, (int)val, enum_ref) == 1)");
                w.Line("return;");
                w.Close();
            }
            if (table)
            {
                w.Line(LuaAPI + ".xlua_pushcstable(L, " + s.Fields.Count + ", type_id);");
                foreach (var f in s.Fields)
                {
                    w.Line(LuaAPI + ".xlua_pushasciistring(L, " + Names.Literal(f.Name) + ");");
                    w.Line(Push(f.Type, "val." + Escape(f.Name), c) + ";");
                    w.Line(LuaAPI + ".lua_rawset(L, -3);");
                }
            }
            else
            {
                w.Line("global::System.IntPtr buff = " + LuaAPI + ".xlua_pushstruct(L, " + (s.Bytes ? Api + ".StructBytes<" + cs + ">.Size" : s.Size.ToString()) + ", type_id);");
                w.Open("if (!" + pack + ".Pack(buff, 0, " + value + "))");
                w.Line("throw " + Api + ".StructPackFailed(" + name + ", val, true);");
                w.Close();
            }
            if (s.IsEnum)
            {
                w.Line(LuaAPI + ".lua_getref(L, enum_ref);");
                w.Line(LuaAPI + ".lua_pushvalue(L, -2);");
                w.Line(LuaAPI + ".xlua_rawseti(L, -2, (int)val);");
                w.Line(LuaAPI + ".lua_pop(L, 1);");
            }
            w.Close();

            w.Line();
            // result: a value C# reads back from Lua (a bridge's result, a get
            // function of ObjectTranslator.Get<T>), where a struct gives
            // default(T) for nil or nothing (owner decision Q35 of 2026-10-28);
            // an argument raises (Q22, Q34).
            w.Open("internal static void Get_" + s.Id + "(global::XLua.ObjectTranslator translator, global::System.IntPtr L, int index, out " + cs + " val, bool result = false)");
            if (!s.IsEnum)
            {
                w.Line("global::System.IntPtr block = " + Api + ".TryStructBuffer(translator, L, index, " + slot + ");");
                w.Line("if (block != global::System.IntPtr.Zero && " + pack + ".UnPack(block, 0, out val)) return;");
            }
            w.Line(LuaTypes + " type = " + LuaAPI + ".lua_type(L, index);");
            w.Open("if (type == " + LuaTypes + ".LUA_TUSERDATA)");
            // Another type's userdata, such as a C# object of another class,
            // raises in StructBuffer as in the other binding modes (owner
            // decision Q36); it threw Exception("invalid userdata for T").
            w.Line("global::System.IntPtr buff = " + Api + ".StructBuffer(translator, L, index, " + slot + ", " + name + ");");
            if (s.IsEnum)
            {
                w.Line("int e;");
                w.Open("if (!" + pack + ".UnPack(buff, 0, out e))");
            }
            else
            {
                w.Open("if (!" + pack + ".UnPack(buff, 0, out val))");
            }
            w.Line("throw " + Api + ".StructUnpackFailed(" + name + ");");
            w.Close();
            if (s.IsEnum) w.Line("val = (" + cs + ")e;");
            w.Close();
            if (!s.IsEnum)
            {
                w.Open("else if (type == " + LuaTypes + ".LUA_TTABLE)");
                w.Line("PackUnpack.UnPack(translator, L, index, out val);");
                w.Close();
            }
            w.Open("else");
            if (s.IsEnum)
            {
                // An argument that is no number or value name raises, as in the
                // other binding modes (owner decision Q34; it threw
                // NullReferenceException or "invalid value for enum T"); a
                // result goes through the enum's caster as before.
                w.Open("if (!result && type != " + LuaTypes + ".LUA_TNUMBER && type != " + LuaTypes + ".LUA_TSTRING)");
                w.Line("throw " + Api + ".StructExpected(L, index, typeof(" + cs + "));");
                w.Close();
                w.Line("val = (" + cs + ")" + Api + ".GetCaster(translator, typeof(" + cs + "))(L, index, null);");
            }
            else
            {
                // nil, a number, a string or nothing raises, as in the other
                // binding modes (ObjectCasters.StructExpected); it threw
                // NullReferenceException. A result where Lua has no value is
                // default(T) (Q35).
                w.Open("if (result && (type == " + LuaTypes + ".LUA_TNIL || type == " + LuaTypes + ".LUA_TNONE))");
                w.Line("val = default(" + cs + ");");
                w.Line("return;");
                w.Close();
                w.Line("object obj = " + Api + ".GetCaster(translator, typeof(" + cs + "))(L, index, null);");
                w.Line("if (obj == null) throw " + Api + ".StructExpected(L, index, typeof(" + cs + "));");
                w.Line("val = (" + cs + ")obj;");
            }
            w.Close();
            w.Close();

            w.Line();
            w.Open("internal static void Update_" + s.Id + "(global::XLua.ObjectTranslator translator, global::System.IntPtr L, int index, " + cs + " val)");
            if (table)
            {
                w.Open("if (" + LuaAPI + ".lua_type(L, index) == " + LuaTypes + ".LUA_TTABLE)");
                w.Line("return;");
                w.Close();
            }
            else
            {
                w.Open("if (" + LuaAPI + ".lua_type(L, index) == " + LuaTypes + ".LUA_TUSERDATA)");
                w.Line("global::System.IntPtr buff = " + Api + ".StructBuffer(translator, L, index, " + slot + ", " + name + ");");
                w.Open("if (!" + pack + ".Pack(buff, 0, " + value + "))");
                w.Line("throw " + Api + ".StructPackFailed(" + name + ", val, false);");
                w.Close();
                w.Close();
            }
            w.Open("else");
            w.Line("throw " + Api + ".StructUpdateFailed(L, index);");
            w.Close();
            w.Close();
        }

        // A type that Lua passes as a table, field by field (the "table cast
        // optimze" part of LuaWrapPusher.tpl.txt).
        static void TableReader(Writer w, StructType s, Compilation c)
        {
            string cs = Names.Cs(s.Type);
            w.Line();
            // result: as for the packed readers above.
            w.Open("internal static void Get_" + s.Id + "(global::XLua.ObjectTranslator translator, global::System.IntPtr L, int index, out " + cs + " val, bool result = false)");
            w.Line(LuaTypes + " type = " + LuaAPI + ".lua_type(L, index);");
            w.Open("if (type == " + LuaTypes + ".LUA_TUSERDATA)");
            if (s.Type.IsValueType)
            {
                // A C# object of another class raises (owner decision Q36); the
                // cast threw the runtime's InvalidCastException.
                w.Line("object obj = " + Api + ".FastGetCSObj(translator, L, index);");
                w.Line("if (!(obj is " + cs + ")) throw " + Api + ".StructExpected(L, index, typeof(" + cs + "));");
                w.Line("val = (" + cs + ")obj;");
            }
            else
            {
                w.Line("val = (" + cs + ")" + Api + ".FastGetCSObj(translator, L, index);");
            }
            w.Close();
            w.Open("else if (type == " + LuaTypes + ".LUA_TTABLE)");
            if (!s.Type.IsValueType)
            {
                w.Line(Api + ".EnterTable(translator, L, index);");
                w.Open("try");
            }
            w.Line("val = " + (s.Type.IsTupleType ? "default(" + cs + ")" : New(s.Type)) + ";");
            var fields = TableFields(s.Type).ToList();
            // A struct table that sets none of the fields raises (Utils.StructTableSetNoField, xLua#751).
            if (fields.Count > 0) w.Line("int top = " + LuaAPI + ".lua_gettop(L);");
            bool countSet = s.Type.IsValueType && fields.Count > 0;
            if (countSet) w.Line("int __xlua_set = 0;");
            foreach (var f in fields)
            {
                w.Open("if (" + Utils + ".LoadField(L, index, " + Names.Literal(f.Name) + "))");
                if (countSet) w.Line("__xlua_set++;");
                // Through the class that declares it: a member of a derived class can hide it.
                string target = SymbolEqualityComparer.Default.Equals(f.ContainingType, s.Type) ? "val" : "((" + Names.Cs(f.ContainingType) + ")val)";
                w.Line(FieldGet(f.Type, "top + 1", target + "." + Escape(f.Name), c) + ";");
                w.Close();
                w.Line(LuaAPI + ".lua_pop(L, 1);");
            }
            if (countSet) w.Line("if (__xlua_set == 0) " + Utils + ".StructTableSetNoField(typeof(" + cs + "));");
            if (!s.Type.IsValueType)
            {
                w.Close();
                w.Open("finally");
                w.Line(Api + ".LeaveTable(translator);");
                w.Close();
            }
            w.Close();
            if (!s.Type.IsValueType)
            {
                w.Open("else if (type == " + LuaTypes + ".LUA_TNIL || type == " + LuaTypes + ".LUA_TNONE)");
                w.Line("val = null;");
                w.Close();
            }
            if (s.Type.IsValueType)
            {
                // A result where Lua has no value is default(T) (Q35).
                w.Open("else if (result && (type == " + LuaTypes + ".LUA_TNIL || type == " + LuaTypes + ".LUA_TNONE))");
                w.Line("val = default(" + cs + ");");
                w.Close();
            }
            w.Open("else");
            if (s.Type.IsValueType)
            {
                // As for the packed structs above (ObjectCasters.StructExpected).
                w.Line("throw " + Api + ".StructExpected(L, index, typeof(" + cs + "));");
            }
            else
            {
                w.Line("throw new global::System.Exception(\"can not cast \" + " + LuaAPI + ".lua_type(L, index) + \" to \" + typeof(" + cs + "));");
            }
            w.Close();
            w.Close();
        }

        // translator.<StructGetName>(L, idx, out target): the generated reader of
        // a GCOptimize type, or ObjectTranslator.Get<T>.
        static string FieldGet(ITypeSymbol t, string idx, string target, Compilation c)
        {
            var s = StructsOf(c).GetterOf(t);
            return s != null ? "Structs.Get_" + s.Id + "(translator, L, " + idx + ", out " + target + ")"
                : "translator.Get<" + Names.Cs(t) + ">(L, " + idx + ", out " + target + ")";
        }

        // ---- PackUnpack (PackUnpack.tpl.txt) ----

        static string PackSource(StructSet set, Compilation c)
        {
            var w = new Writer { Indent = 2 };
            foreach (var s in set.Packed)
            {
                string cs = Names.Cs(s.Type);
                if (s.IsRoot) RootUnPack(w, s, c);
                if (s.Bytes)
                {
                    w.Line();
                    w.Open("internal static bool Pack(global::System.IntPtr buff, int offset, " + cs + " field)");
                    w.Line("return " + Api + ".StructBytes<" + cs + ">.Pack(buff, ref field);");
                    w.Close();
                    w.Line();
                    w.Open("internal static bool UnPack(global::System.IntPtr buff, int offset, out " + cs + " field)");
                    w.Line("return " + Api + ".StructBytes<" + cs + ">.UnPack(buff, out field);");
                    w.Close();
                    continue;
                }

                w.Line();
                w.Open("internal static bool Pack(global::System.IntPtr buff, int offset, " + cs + " field)");
                int offset = 0;
                if (s.Groups == null)
                {
                    foreach (var f in s.Fields)
                    {
                        w.Open("if (!" + PackClass(f.Type) + "Pack(buff, " + Offset(offset) + ", field." + Escape(f.Name) + "))");
                        w.Line("return false;");
                        w.Close();
                        offset += f.Size;
                    }
                }
                else
                {
                    foreach (var g in s.Groups)
                    {
                        w.Open("if (!" + LuaAPI + ".xlua_pack_float" + (g.Count == 1 ? "" : g.Count.ToString()) + "(buff, " + Offset(offset)
                            + string.Concat(g.Select(f => ", field." + Escape(f.Name))) + "))");
                        w.Line("return false;");
                        w.Close();
                        offset += g.Count * 4;
                    }
                }
                w.Line("return true;");
                w.Close();

                w.Line();
                w.Open("internal static bool UnPack(global::System.IntPtr buff, int offset, out " + cs + " field)");
                w.Line("field = default(" + cs + ");");
                offset = 0;
                if (s.Groups == null)
                {
                    foreach (var f in s.Fields)
                    {
                        string unpack = PackClass(f.Type) + "UnPack";
                        if (f.IsField && !s.Unaligned)
                        {
                            w.Open("if (!" + unpack + "(buff, " + Offset(offset) + ", out field." + Escape(f.Name) + "))");
                            w.Line("return false;");
                            w.Close();
                        }
                        else
                        {
                            w.Line("var __gen_" + f.Name + " = field." + Escape(f.Name) + ";");
                            w.Open("if (!" + unpack + "(buff, " + Offset(offset) + ", out __gen_" + f.Name + "))");
                            w.Line("return false;");
                            w.Close();
                            w.Line("field." + Escape(f.Name) + " = __gen_" + f.Name + ";");
                        }
                        offset += f.Size;
                    }
                }
                else
                {
                    foreach (var g in s.Groups)
                    {
                        foreach (var f in g) w.Line("float __gen_" + f.Name + " = default(float);");
                        w.Open("if (!" + LuaAPI + ".xlua_unpack_float" + (g.Count == 1 ? "" : g.Count.ToString()) + "(buff, " + Offset(offset)
                            + string.Concat(g.Select(f => ", out __gen_" + f.Name)) + "))");
                        w.Line("return false;");
                        w.Close();
                        foreach (var f in g) w.Line("field." + Escape(f.Name) + " = __gen_" + f.Name + ";");
                        offset += g.Count * 4;
                    }
                }
                w.Line("return true;");
                w.Close();
            }
            return w.ToString();
        }

        // A configured struct from a Lua table, field by field.
        static void RootUnPack(Writer w, StructType s, Compilation c)
        {
            string cs = Names.Cs(s.Type);
            w.Line();
            w.Open("internal static void UnPack(global::XLua.ObjectTranslator translator, global::System.IntPtr L, int idx, out " + cs + " val)");
            if (s.FromTable != null)
            {
                w.Line("object obj = " + Api + ".TableToStruct(translator, L, idx, typeof(" + cs + "));");
                w.Line("if (obj == null) throw " + Api + ".StructExpected(L, idx, typeof(" + cs + "));");
                w.Line("val = (" + cs + ")obj;");
                w.Close();
                return;
            }
            w.Line("val = " + (s.Type.IsTupleType ? "default(" + cs + ")" : New(s.Type)) + ";");
            if (s.Fields.Count > 0)
            {
                w.Line("int top = " + LuaAPI + ".lua_gettop(L);");
                w.Line("int __xlua_set = 0;");
            }
            foreach (var f in s.Fields)
            {
                w.Open("if (" + Utils + ".LoadField(L, idx, " + Names.Literal(f.Name) + "))");
                w.Line("__xlua_set++;");
                if (f.IsField && !s.Unaligned)
                {
                    w.Line(FieldGet(f.Type, "top + 1", "val." + Escape(f.Name), c) + ";");
                }
                else
                {
                    w.Line("var __gen_" + f.Name + " = val." + Escape(f.Name) + ";");
                    w.Line(FieldGet(f.Type, "top + 1", "__gen_" + f.Name, c) + ";");
                    w.Line("val." + Escape(f.Name) + " = __gen_" + f.Name + ";");
                }
                w.Close();
                w.Line(LuaAPI + ".lua_pop(L, 1);");
            }
            if (s.Fields.Count > 0)
            {
                // A table that sets none of the fields raises (Utils.StructTableSetNoField, xLua#751).
                w.Line("if (__xlua_set == 0) " + Utils + ".StructTableSetNoField(typeof(" + cs + "));");
            }
            w.Close();
        }

        static readonly System.Text.RegularExpressions.Regex StructCall = new System.Text.RegularExpressions.Regex(@"\bStructs\.(?:Push|Get|Update)_(\w+)\(");

        // Types configured only by a referenced assembly (its own registration
        // covers them there) are written here only when this assembly's code
        // uses them: `used` is the generated wrappers and bridges, and the
        // helpers of the types kept pull in the types they use in turn.
        static void TrimStructs(StructSet set, string used, Compilation c)
        {
            var byId = set.Values.Concat(set.Tables).ToDictionary(s => s.Id);
            var keep = new HashSet<string>();
            var pending = new Queue<string>();
            Action<string> scan = text =>
            {
                foreach (System.Text.RegularExpressions.Match m in StructCall.Matches(text))
                {
                    string id = m.Groups[1].Value;
                    if (byId.ContainsKey(id) && keep.Add(id)) pending.Enqueue(id);
                }
            };
            foreach (var s in byId.Values.Where(s => s.Own))
            {
                if (keep.Add(s.Id)) pending.Enqueue(s.Id);
            }
            scan(used);
            while (pending.Count > 0)
            {
                var s = byId[pending.Dequeue()];
                var w = new Writer();
                if (set.Tables.Contains(s))
                {
                    TableReader(w, s, c);
                }
                else
                {
                    ValuePushers(w, s, c);
                    if (!s.IsEnum) RootUnPack(w, s, c);
                }
                scan(w.ToString());
            }
            set.Values.RemoveAll(s => !keep.Contains(s.Id));
            set.Tables.RemoveAll(s => !keep.Contains(s.Id));
            // Pack/UnPack for the packable structs kept and their struct fields.
            var packed = set.Packed.ToDictionary(s => s.Clr);
            var reach = new HashSet<string>();
            Action<string> walk = null;
            walk = clr =>
            {
                StructType p;
                if (!packed.TryGetValue(clr, out p) || !reach.Add(clr)) return;
                foreach (var f in p.Fields) walk(Names.Clr(f.Type));
            };
            foreach (var s in set.Values.Where(s => !s.IsEnum)) walk(s.Clr);
            set.Packed.RemoveAll(s => !reach.Contains(s.Clr));
        }

        static readonly Dictionary<SpecialType, string> FieldKinds = new Dictionary<SpecialType, string>
        {
            { SpecialType.System_SByte, "i1" }, { SpecialType.System_Byte, "u1" }, { SpecialType.System_Int16, "i2" },
            { SpecialType.System_UInt16, "u2" }, { SpecialType.System_Char, "u2" }, { SpecialType.System_Int32, "i4" },
            { SpecialType.System_UInt32, "u4" }, { SpecialType.System_Int64, "i8" }, { SpecialType.System_UInt64, "u8" },
            { SpecialType.System_Single, "f4" }, { SpecialType.System_Double, "f8" }, { SpecialType.System_Boolean, "b1" },
        };

        // The fields of a packed struct that xlua.c reads and writes itself
        // (BindingApi.StructFields), at the offsets of PackSource. A property is
        // read there only when it is Unity's: a game's own can compute, or be
        // hotfixed. A struct with one anywhere in what is packed has no fields there at
        // all: the probe would run its getter, with values it may not expect, while
        // the type is registered. With a packed property nothing is written there, since C# packs
        // all values again after a write, and the property may depend on the field.
        static void NativeFields(Writer w, INamedTypeSymbol type, Compilation c)
        {
            var s = StructsOf(c).PushedType(type);
            if (s == null || s.IsEnum || s.Bytes || s.Flag == 1 || s.Size <= 0 || s.GamesProperties) return;
            bool written = s.Fields.All(f => f.IsField);
            // The probe cannot tell two bools apart.
            bool bools = s.Fields.Count(f => f.Type.SpecialType == SpecialType.System_Boolean) == 1;
            var list = new StringBuilder();
            var values = new List<string>();
            int offset = 0;
            foreach (var f in s.Fields)
            {
                string kind;
                bool isBool = f.Type.SpecialType == SpecialType.System_Boolean;
                if (FieldKinds.TryGetValue(f.Type.SpecialType, out kind) && (bools || !isBool)
                    && f.Name.All(ch => ch < 128) && values.Count < 100)
                {
                    list.Append(kind).Append(offset).Append(written ? ' ' : '-').Append(f.Name).Append(';');
                    values.Add("probe." + Escape(f.Name) + " = " + (isBool ? "true" : "(" + Names.Cs(f.Type) + ")" + (values.Count + 2)) + ";");
                }
                offset += f.Size;
            }
            if (values.Count == 0) return;
            w.Line("var probe = default(" + Names.Cs(type) + ");");
            foreach (var v in values) w.Line(v);
            w.Line("PackUnpack.Pack(" + LuaAPI + ".xlua_struct_probe(L, " + s.Size + "), 0, probe);");
            w.Line(Api + ".StructFields(L, " + Names.Literal(list.ToString()) + ");");
        }

        // Operators and functions of Unity's vectors that xlua.c calculates
        // (BindingApi.StructMaths): the name, xlua.c's letter and the number of floats.
        // Only for the struct as Unity has it, with its floats in order.
        static void NativeMaths(Writer w, ClassInfo info, Compilation c, bool isStatic)
        {
            var type = info.Type;
            string name = type.ToDisplayString();
            int size = name == "UnityEngine.Vector2" ? 2 : name == "UnityEngine.Vector3" ? 3 : name == "UnityEngine.Vector4" || name == "UnityEngine.Quaternion" ? 4 : 0;
            var s = size == 0 ? null : StructsOf(c).PushedType(type);
            if (s == null || s.Bytes || s.Flag == 1 || s.Fields.Any(f => !f.IsField || f.Type.SpecialType != SpecialType.System_Single)
                || string.Concat(s.Fields.Select(f => f.Name)) != "xyzw".Substring(0, size)) return;
            bool quaternion = name == "UnityEngine.Quaternion";
            Func<IEnumerable<string>, string> list = entries => string.Concat(entries.Select(e => e + size + ";"));
            Action<string, string> line = (idx, entries) =>
            {
                if (entries.Length > 0) w.Line(Api + ".StructMaths(L, " + Utils + "." + idx + ", " + Names.Literal(entries) + ");");
            };
            if (!isStatic)
            {
                var letters = quaternion ? new Dictionary<string, string> { { "op_Multiply", "__mul t" }, { "op_Equality", "__eq w" } }
                    : new Dictionary<string, string> { { "op_Addition", "__add a" }, { "op_Subtraction", "__sub s" }, { "op_Multiply", "__mul m" },
                        { "op_Division", "__div d" }, { "op_UnaryNegation", "__unm n" }, { "op_Equality", "__eq e" } };
                line("OBJ_META_IDX", list(info.Operators.Where(o => letters.ContainsKey(o.Name)).Select(o => letters[o.Name])));
                if (!quaternion)
                    line("GETTER_IDX", list(info.Getters.Where(g => !g.IsStatic && (g.Name == "magnitude" || g.Name == "sqrMagnitude")).Select(g => g.Name + (g.Name == "magnitude" ? " l" : " q"))));
                return;
            }
            var functions = new Dictionary<string, string> { { "Dot", "Dot o" } };
            if (!quaternion) functions.Add("Distance", "Distance i");
            if (size == 3) functions.Add("Cross", "Cross x");
            line("CLS_IDX", list(info.Methods.Where(m => m.IsStatic && m.Overloads.Count == 1 && functions.ContainsKey(m.Name)).Select(m => functions[m.Name])));
            line("CLS_META_IDX", list(new[] { "__call c" }));
        }

        static string Offset(int offset)
        {
            return offset == 0 ? "offset" : "offset + " + offset;
        }

        // Primitive and decimal fields go through XLua.CopyByValue, struct fields
        // through the overloads of this class.
        static string PackClass(ITypeSymbol t)
        {
            return MemberContext.IsPrimitive(t) || t.SpecialType == SpecialType.System_Decimal ? "global::XLua.CopyByValue." : "";
        }

        // ---- registration and manifest ----

        static string StructRegistration(StructSet set)
        {
            var sb = new StringBuilder();
            // One call and one delegate per type (Ops above).
            foreach (var s in set.Values)
            {
                string cs = Names.Cs(s.Type);
                sb.Append("            b.Struct(typeof(").Append(cs).Append("), typeof(").Append(cs).Append("[]), Structs.Ops_").Append(s.Id).Append(");\n");
            }
            foreach (var s in set.Tables)
            {
                string cs = Names.Cs(s.Type);
                sb.Append("            b.Caster(typeof(").Append(cs).Append("), typeof(").Append(cs).Append("[]), Structs.Ops_").Append(s.Id).Append(");\n");
            }
            return sb.ToString();
        }

        // The GCOptimize part of the manifest, for Test/Native/surface_diff.py:
        // the pushed and table-read types with their layout, and the types with
        // Pack/UnPack. Generator.cs StructSurface writes the same.
        static string StructManifest(StructSet set)
        {
            var json = new Json().BeginArray();
            foreach (var s in set.Values.Concat(set.Tables).OrderBy(s => s.Clr, StringComparer.Ordinal))
            {
                bool value = s.IsEnum || s.Size != -1 || s.Bytes;
                json.BeginObject().Key("type").Value(s.Clr).Key("kind").Value(s.IsEnum ? "enum" : value ? "value" : "table")
                    .Key("pushed").Value(set.Pushed.Contains(s.Clr)).Key("flag").Value(s.IsEnum ? 0 : s.Flag).Key("size").Value(value ? s.Size : -1);
                json.Key("fields").BeginArray();
                if (!s.IsEnum)
                {
                    var fields = value ? s.Fields.Select(f => f.Name + " " + Names.Clr(f.Type) + (f.IsField ? "" : " property"))
                        : TableFields(s.Type).Select(f => f.Name + " " + Names.Clr(f.Type));
                    foreach (var f in fields) json.Value(f);
                }
                json.EndArray();
                json.Key("groups").BeginArray();
                if (value && !s.IsEnum && s.Groups != null) foreach (var g in s.Groups) json.Value(g.Count);
                json.EndArray();
                json.EndObject();
            }
            json.EndArray();
            return json.ToString();
        }

        static string PackManifest(StructSet set)
        {
            var json = new Json().BeginArray();
            foreach (var s in set.Packed) json.Value(s.Clr + (s.IsRoot ? " root" : ""));
            return json.EndArray().ToString();
        }
    }
}
