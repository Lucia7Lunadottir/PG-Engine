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
        private UpdateModel(string part, IReadOnlyList<SystemModel> systems)
        {
            Part = part;
            Systems = systems;
        }

        /// <summary>Вторая половина struct.</summary>
        public string Part { get; }

        public IReadOnlyList<SystemModel> Systems { get; }

        public static UpdateModel? From(INamedTypeSymbol type, StructDeclarationSyntax node, ICollection<Diagnostic> problems)
        {
            var methods = SystemModel.Calls.Keys.SelectMany(n => type.GetMembers(n).OfType<IMethodSymbol>().Where(m => !m.IsStatic).Take(1)).ToList();
            bool isPartial = node.Modifiers.Any(SyntaxKind.PartialKeyword);
            var name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var buttons = InputModel.From(type, name);          // OnJump() и подобные: кнопки как события
            if (!isPartial || type.ContainingType != null)
            {
                if (methods.Count > 0 || buttons is not null)
                    problems.Add(Diagnostic.Create(Problems.NotPartial, node.Identifier.GetLocation(), type.Name));
                return null;
            }
            var body = "";
            if (!type.InstanceConstructors.Any(c => c.Parameters.Length == 0 && !c.IsImplicitlyDeclared))
                body += $"        public {type.Name}() {{ }}\n";
            var systems = new List<SystemModel>();
            if (buttons is { } b)
            {
                body += b.Part;
                systems.Add(b.System);
            }
            foreach (var method in methods)
            {
                var list = string.Concat(method.Parameters.Select(p => $", {Word(p)}{p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)} {p.Name}"));
                var pass = string.Join(", ", method.Parameters.Select(p => Word(p) + p.Name));
                body += $"        internal static void Pg{method.Name}(ref {name} pgSelf{list}) => pgSelf.{method.Name}({pass});\n";
                if (!(SystemModel.From(method, problems, name) is { } system)) return null;
                systems.Add(system);
            }
            var part = $"    partial struct {type.Name}\n    {{\n{body}    }}\n";
            var home = type.ContainingNamespace;
            return new UpdateModel(home is null || home.IsGlobalNamespace ? part : $"namespace {home.ToDisplayString()}\n{{\n{part}}}\n", systems);
        }

        private static string Word(IParameterSymbol p) => p.RefKind == RefKind.Ref ? "ref " : p.RefKind == RefKind.In ? "in " : "";
    }
}
