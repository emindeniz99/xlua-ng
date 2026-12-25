// How many overloads each method has before the linker runs, for the development
// player's message about stripped overloads (Assets/XLua/Src/OverloadCounts.cs).
//
// The compiler sees the player's own assemblies whole: the Editor's have other
// members, and a stripped player has fewer. XLua's assembly gets the counts of
// .NET and the engine, each other assembly those of its own types and of the
// assemblies that it references and that do not reference xLua.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace XLua.SourceGenerator
{
    internal static class OverloadCounts
    {
        const string Runtime = "XLua.Binding.OverloadCounts";
        internal const string File = "XLua.OverloadCounts.g.cs";
        // As in the runtime: 59 bits of the hash, 5 of the count.
        internal const int CountBits = 5;
        const int Most = (1 << CountBits) - 1;

        public static ImmutableArray<ulong> Of(Compilation compilation, CancellationToken ct)
        {
            var runtime = compilation.GetTypeByMetadataName(Runtime);
            if (runtime == null) return ImmutableArray<ulong>.Empty;
            bool xlua = SymbolEqualityComparer.Default.Equals(runtime.ContainingAssembly, compilation.Assembly);
            var entries = new SortedSet<ulong>();
            if (!xlua) Add(entries, compilation.Assembly.GlobalNamespace, ct);
            foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                string name = assembly.Identity.Name;
                if (name == "XLua" || name == "XLua.Core" || xlua != IsPlatform(name)) continue;
                if (!xlua && assembly.Modules.Any(m => m.ReferencedAssemblies.Any(r => r.Name == runtime.ContainingAssembly.Name))) continue;
                Add(entries, assembly.GlobalNamespace, ct);
            }
            return entries.ToImmutableArray();
        }

        // .NET and the engine's modules, which every assembly references. UnityEngine.UI is a package.
        static bool IsPlatform(string name)
        {
            return name == "netstandard" || name == "mscorlib" || name == "System" || name.StartsWith("System.", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.", StringComparison.Ordinal) || name == "UnityEngine"
                || name.StartsWith("UnityEngine.", StringComparison.Ordinal) && name.EndsWith("Module", StringComparison.Ordinal);
        }

        static void Add(SortedSet<ulong> entries, INamespaceOrTypeSymbol container, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var member in container.GetMembers())
            {
                if (member is INamespaceSymbol ns) Add(entries, ns, ct);
                else if (member is INamedTypeSymbol type && type.DeclaredAccessibility == Accessibility.Public)
                {
                    if (type.TypeKind == TypeKind.Class || type.TypeKind == TypeKind.Struct) AddType(entries, type);
                    Add(entries, type, ct);
                }
            }
        }

        static void AddType(SortedSet<ulong> entries, INamedTypeSymbol type)
        {
            string typeName = null;
            foreach (var group in type.GetMembers().OfType<IMethodSymbol>().Where(IsMethod).GroupBy(m => m.MetadataName))
            {
                int count = group.Count(Counts);
                // One is enough where Lua would get the method of a base class instead.
                if (count == 0 || count == 1 && (group.Key == ".ctor" || !InBase(type, group.Key))) continue;
                typeName = typeName ?? ReflectionName(type);
                Add(entries, typeName, group.Key, count);
                if (group.Key != ".ctor") AddBases(entries, type, group);
            }
        }

        // Lua gets the methods declared here in the place of an overload of a base class that is gone, also of its only one.
        // One with the same parameters is not missed: the method here hides it.
        static void AddBases(SortedSet<ulong> entries, INamedTypeSymbol type, IGrouping<string, IMethodSymbol> group)
        {
            for (var b = type.BaseType; b != null; b = b.BaseType)
            {
                var inherited = b.GetMembers().OfType<IMethodSymbol>().Where(m => m.MetadataName == group.Key && IsMethod(m) && Counts(m)).ToList();
                if (inherited.Count == 1 && !group.Any(m => SameParameters(m, inherited[0]))) Add(entries, ReflectionName(b), group.Key, 1);
            }
        }

        static bool SameParameters(IMethodSymbol a, IMethodSymbol b)
        {
            return a.Parameters.Length == b.Parameters.Length
                && a.Parameters.Zip(b.Parameters, (x, y) => SymbolEqualityComparer.Default.Equals(x.Type, y.Type)).All(same => same);
        }

        static void Add(SortedSet<ulong> entries, string typeName, string method, int count)
        {
            entries.Add(Hash(typeName + "." + method) << CountBits | (uint)Math.Min(count, Most));
        }

        static bool IsMethod(IMethodSymbol m)
        {
            return m.DeclaredAccessibility == Accessibility.Public
                && (m.MethodKind == MethodKind.Ordinary || m.MethodKind == MethodKind.UserDefinedOperator
                    // A struct's own constructor without arguments is not in the assembly.
                    || m.MethodKind == MethodKind.Constructor && !(m.IsImplicitlyDeclared && m.ContainingType.IsValueType));
        }

        // The overloads that the runtime counts, too: Lua cannot call the others in any build.
        static bool Counts(IMethodSymbol m)
        {
            return !m.IsOverride && !m.IsGenericMethod && MemberContext.Unbindable(m) == null && !MemberContext.IsUnsupported(m.ReturnType)
                && !m.Parameters.Any(p => MemberContext.IsUnsupported(p.Type));
        }

        static bool InBase(INamedTypeSymbol type, string name)
        {
            for (var b = type.BaseType; b != null; b = b.BaseType)
            {
                if (b.GetMembers(name).OfType<IMethodSymbol>().Any(IsMethod)) return true;
            }
            return false;
        }

        // Type.FullName of the type definition.
        static string ReflectionName(INamedTypeSymbol type)
        {
            string name = type.MetadataName;
            for (var outer = type.ContainingType; outer != null; outer = outer.ContainingType) name = outer.MetadataName + "+" + name;
            for (var t = type.ContainingNamespace; t != null && !t.IsGlobalNamespace; t = t.ContainingNamespace) name = t.MetadataName + "." + name;
            return name;
        }

        internal static ulong Hash(string text)
        {
            ulong hash = 14695981039346656037;
            foreach (char c in text) hash = unchecked((hash ^ c) * 1099511628211);
            return hash >> CountBits;
        }

        public static void Emit(SourceProductionContext spc, AssemblyInfo assembly, EquatableArray<ulong> entries)
        {
            if (entries.Length == 0) return;
            var sb = new StringBuilder();
            sb.Append("// <auto-generated/>\n");
            sb.Append("// xLua source generator: how many overloads the methods have before the linker removes some.\n");
            sb.Append("#nullable disable\n");
            sb.Append("namespace ").Append(Names.GeneratedNamespace(assembly.Name)).Append("\n{\n");
            if (assembly.HasPreserve) sb.Append("    [global::UnityEngine.Scripting.Preserve]\n");
            sb.Append("    internal static class OverloadCounts\n    {\n");
            if (assembly.HasRuntimeInitialize)
            {
                sb.Append("        [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]\n");
            }
            if (assembly.HasPreserve) sb.Append("        [global::UnityEngine.Scripting.Preserve]\n");
            sb.Append("        internal static void Register()\n        {\n");
            sb.Append("            global::").Append(Runtime).Append(".Add(new ulong[] {");
            int i = 0;
            foreach (ulong entry in entries) sb.Append(i++ % 8 == 0 ? "\n                " : " ").Append(entry).Append("UL,");
            sb.Append("\n            });\n        }\n    }\n}\n");
            spc.AddSource(File, SourceText.From(sb.ToString(), Encoding.UTF8));
        }
    }
}
