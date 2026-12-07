using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PG.Generators
{
    /// <summary>Компонент с методом Update внутри, как MonoBehaviour. Пишет за человека недостающую половину struct.</summary>
    internal sealed class UpdateModel
    {
        private UpdateModel(string part, SystemModel? system)
        {
            Part = part;
            System = system;
        }

        /// <summary>Вторая половина struct.</summary>
        public string Part { get; }

        public SystemModel? System { get; }

        public static UpdateModel? From(INamedTypeSymbol type, StructDeclarationSyntax node, ICollection<Diagnostic> problems)
        {
            var update = type.GetMembers("Update").OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic);
            bool isPartial = node.Modifiers.Any(SyntaxKind.PartialKeyword);
            if (!isPartial || type.ContainingType != null)
            {
                if (update != null) problems.Add(Diagnostic.Create(Problems.NotPartial, node.Identifier.GetLocation(), type.Name));
                return null;
            }
            var body = "";
            if (!type.InstanceConstructors.Any(c => c.Parameters.Length == 0 && !c.IsImplicitlyDeclared)) body += $"        public {type.Name}() {{ }}\n";
            SystemModel? system = null;
            if (update != null)
            {
                var name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                var list = string.Concat(update.Parameters.Select(p => $", {Word(p)}{p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)} {p.Name}"));
                var pass = string.Join(", ", update.Parameters.Select(p => Word(p) + p.Name));
                body += $"        internal static void PgUpdate(ref {name} self{list}) => self.Update({pass});\n";
                system = SystemModel.From(update, problems, name);
                if (system is null) return null;
            }
            var part = $"    partial struct {type.Name}\n    {{\n{body}    }}\n";
            var home = type.ContainingNamespace;
            return new UpdateModel(home is null || home.IsGlobalNamespace ? part : $"namespace {home.ToDisplayString()}\n{{\n{part}}}\n", system);
        }

        private static string Word(IParameterSymbol p) => p.RefKind == RefKind.Ref ? "ref " : p.RefKind == RefKind.In ? "in " : "";
    }
}
