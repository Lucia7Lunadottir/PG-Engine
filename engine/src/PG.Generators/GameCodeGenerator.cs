using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PG.Generators
{
    /// <summary>
    /// Находит в коде игры компоненты и системы и пишет за человека код, который их подключает.
    /// Смотрит только на struct с интерфейсом и методы с [System]: обходить весь код большого проекта слишком долго
    /// (замер 07.12.2026, 135 тысяч строк: обход всего добавлял к сборке 4 секунды).
    /// </summary>
    [Generator]
    public sealed class GameCodeGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var structs = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is StructDeclarationSyntax { BaseList: not null }, ReadStruct);
            var systems = context.SyntaxProvider.ForAttributeWithMetadataName(
                "PG.SystemAttribute", static (node, _) => node is MethodDeclarationSyntax, ReadSystem);
            context.RegisterSourceOutput(structs.Collect().Combine(systems.Collect()), static (output, all) => Write(output, all.Left, all.Right));
        }

        private static Found ReadStruct(GeneratorSyntaxContext context, CancellationToken stop)
        {
            if (!(context.SemanticModel.GetDeclaredSymbol(context.Node, stop) is INamedTypeSymbol type)
                || type.DeclaringSyntaxReferences[0].GetSyntax(stop) != context.Node) return Found.Nothing;
            var problems = new List<Diagnostic>();
            if (ComponentModel.IsInput(type))
                return new Found($"        code.AddInput<{type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}>();\n", "", problems);
            if (!ComponentModel.IsComponent(type)) return Found.Nothing;
            var model = ComponentModel.From(type, problems);
            if (model is null) return new Found("", "", problems);
            var update = UpdateModel.From(type, (StructDeclarationSyntax)context.Node, problems);
            var systems = update?.Systems ?? (IReadOnlyList<SystemModel>)System.Array.Empty<SystemModel>();
            return new Found(model.Registration + string.Concat(systems.Select(s => $"        code.AddSystem<{s.ClassName}>();\n")),
                             model.Source + string.Concat(systems.Select(s => s.Source)), problems, update?.Part ?? "");
        }

        private static Found ReadSystem(GeneratorAttributeSyntaxContext context, CancellationToken stop)
        {
            var problems = new List<Diagnostic>();
            var model = SystemModel.From((IMethodSymbol)context.TargetSymbol, problems);
            return new Found(model is null ? "" : $"        code.AddSystem<{model.ClassName}>();\n", model?.Source ?? "", problems);
        }

        private static void Write(SourceProductionContext output, ImmutableArray<Found> structs, ImmutableArray<Found> systems)
        {
            var text = new StringBuilder("// Написано движком. Не править.\n#nullable enable\nnamespace PG.Generated;\n\n");
            text.Append("public static class GameCodeList\n{\n    public static void Fill(global::PG.GameCode code)\n    {\n");
            foreach (var found in structs.Concat(systems))
            {
                text.Append(found.Registration);
                foreach (var problem in found.Problems) output.ReportDiagnostic(problem);
            }
            text.Append("    }\n}\n\n");
            foreach (var found in structs.Concat(systems)) text.Append(found.Source).Append('\n');
            output.AddSource("GameCode.g.cs", text.ToString());
            var parts = string.Concat(structs.Select(s => s.Part));
            if (parts.Length > 0)
                output.AddSource("GameParts.g.cs", "// Написано движком. Не править.\n#nullable enable\n" + parts);
        }
    }
}
