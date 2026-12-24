using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace XLua.SourceGenerator
{
    // The diagnostic ids of the [Experimental] members and types (C# 12) that a
    // generated file names. Using one is a compile error with that id, which the
    // user accepted by configuring the type: the file turns off these ids.
    internal sealed class Experimental
    {
        readonly HashSet<ISymbol> seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        readonly SortedSet<string> ids = new SortedSet<string>(System.StringComparer.Ordinal);

        // A member with the types of its signature, or a type with its type
        // arguments; both with what contains them, up to the assembly.
        public void Add(ISymbol symbol)
        {
            if (symbol is IArrayTypeSymbol array)
            {
                Add(array.ElementType);
                return;
            }
            if (symbol == null || !seen.Add(symbol)) return;
            foreach (var a in symbol.GetAttributes())
            {
                if (a.AttributeClass != null && a.AttributeClass.Name == "ExperimentalAttribute" && a.ConstructorArguments.Length > 0
                    && a.AttributeClass.ToDisplayString() == "System.Diagnostics.CodeAnalysis.ExperimentalAttribute"
                    && a.ConstructorArguments[0].Value is string id && Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(id)) ids.Add(id);
            }
            Add(symbol.ContainingType);
            if (symbol.ContainingType == null) Add(symbol.ContainingModule);
            Add(symbol is IModuleSymbol ? symbol.ContainingAssembly : null);
            switch (symbol)
            {
                case INamedTypeSymbol type:
                    foreach (var t in type.TypeArguments) Add(t);
                    break;
                case ITypeParameterSymbol parameter:
                    foreach (var t in parameter.ConstraintTypes) Add(t);
                    break;
                case IMethodSymbol method:
                    Add(method.ReturnType);
                    foreach (var p in method.Parameters) Add(p.Type);
                    foreach (var t in method.TypeArguments) Add(t);
                    break;
                case IPropertySymbol property:
                    Add(property.Type);
                    foreach (var p in property.Parameters) Add(p.Type);
                    break;
                case IFieldSymbol field:
                    Add(field.Type);
                    break;
                case IEventSymbol e:
                    Add(e.Type);
                    break;
            }
        }

        public void Add(IEnumerable<string> pragmas)
        {
            foreach (var pragma in pragmas.Where(p => p.Length > 0)) ids.UnionWith(pragma.Substring(Disable.Length).TrimEnd('\n').Split(new[] { ", " }, System.StringSplitOptions.None));
        }

        const string Disable = "#pragma warning disable ";

        // The #pragma line, or "".
        public override string ToString()
        {
            return ids.Count == 0 ? "" : Disable + string.Join(", ", ids) + "\n";
        }
    }
}
