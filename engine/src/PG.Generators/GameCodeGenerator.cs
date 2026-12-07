using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PG.Generators
{
    /// <summary>Находит в коде игры компоненты и системы и пишет за человека код, который их подключает.</summary>
    [Generator]
    public sealed class GameCodeGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) => Run(output, compilation));

        private static void Run(SourceProductionContext output, Compilation compilation)
        {
            var problems = new List<Diagnostic>();
            var components = new List<ComponentModel>();
            var systems = new List<SystemModel>();
            var inputs = new List<string>();
            foreach (var tree in compilation.SyntaxTrees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var node in tree.GetRoot(output.CancellationToken).DescendantNodes())
                {
                    if (node is StructDeclarationSyntax s && model.GetDeclaredSymbol(s) is INamedTypeSymbol type && ComponentModel.IsComponent(type)
                        && type.DeclaringSyntaxReferences[0].GetSyntax() == node && ComponentModel.From(type, problems) is { } component)
                        components.Add(component);
                    if (node is StructDeclarationSyntax i && model.GetDeclaredSymbol(i) is INamedTypeSymbol input && ComponentModel.IsInput(input))
                        inputs.Add($"        code.AddInput<{input.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}>();\n");
                    if (node is MethodDeclarationSyntax m && m.AttributeLists.Count > 0 && model.GetDeclaredSymbol(m) is IMethodSymbol method
                        && method.GetAttributes().Any(SystemModel.IsSystem) && SystemModel.From(method, systems.Count, problems) is { } system)
                        systems.Add(system);
                }
            }
            problems.ForEach(output.ReportDiagnostic);

            var text = new StringBuilder("// Написано движком. Не править.\n#nullable enable\nnamespace PG.Generated;\n\n");
            text.Append("public static class GameCodeList\n{\n    public static void Fill(global::PG.GameCode code)\n    {\n");
            components.ForEach(c => text.Append(c.Registration));
            inputs.ForEach(i => text.Append(i));
            systems.ForEach(s => text.Append($"        code.AddSystem<{s.ClassName}>();\n"));
            text.Append("    }\n}\n\n");
            systems.ForEach(s => text.Append(s.Source).Append('\n'));
            output.AddSource("GameCode.g.cs", text.ToString());
        }
    }
}
