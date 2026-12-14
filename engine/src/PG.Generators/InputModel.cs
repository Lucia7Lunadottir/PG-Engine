using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace PG.Generators
{
    /// <summary>
    /// Кнопки управления как события, как PlayerInput в Unity (Send Messages; её 12.12: «как привязать события к Input — не в
    /// Update ведь проверять»): у компонента <c>void OnJump()</c> — зовётся в кадр, когда действие Jump сработало (Performed),
    /// <c>OnJumpStarted()</c> — жест начался, <c>OnJumpCanceled()</c> — сорвался. Можно с параметром <c>ObjectLink self</c>.
    /// Генератор пишет одну систему на компонент: она смотрит кнопки и зовёт нужные методы.
    /// </summary>
    internal static class InputModel
    {
        private static readonly (string Suffix, string Flag)[] Moments = { ("", "Performed"), ("Started", "Started"), ("Canceled", "Canceled") };

        /// <summary>Часть struct (метод PgInput) и система; null — у компонента нет On-методов кнопок.</summary>
        public static (string Part, SystemModel System)? From(INamedTypeSymbol type, string name)
        {
            if (!(Input(type.ContainingAssembly) is { } input)) return null;
            var lines = new List<string>();
            foreach (var button in input.GetMembers().OfType<IFieldSymbol>().Where(f => f.Type.ToDisplayString() == "PG.ButtonControl"))
                foreach (var (suffix, flag) in Moments)
                    if (type.GetMembers("On" + button.Name + suffix).OfType<IMethodSymbol>().FirstOrDefault(Fits) is { } method)
                        lines.Add($"            if (input.{button.Name}.{flag}) pgSelf.{method.Name}({(method.Parameters.Length == 1 ? "self" : "")});");
            if (lines.Count == 0) return null;
            var inputName = input.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var part = $"        internal static void PgInput(ref {name} pgSelf, in {inputName} input, global::PG.ObjectLink self)\n        {{\n{string.Join("\n", lines)}\n        }}\n";
            return (part, SystemModel.ForInput(type, name, inputName));
        }

        /// <summary>Управление игры: GameInput, который пишет редактор; нет его — первое другое (у тестов движка — своё).</summary>
        private static INamedTypeSymbol? Input(IAssemblySymbol game)
        {
            if (game.GetTypeByMetadataName("GameInput") is { } named && ComponentModel.IsInput(named))
                return named;
            return Walk(game.GlobalNamespace).FirstOrDefault(ComponentModel.IsInput);
        }

        private static IEnumerable<INamedTypeSymbol> Walk(INamespaceSymbol space)
        {
            foreach (var t in space.GetTypeMembers()) yield return t;
            foreach (var inner in space.GetNamespaceMembers())
                foreach (var t in Walk(inner)) yield return t;
        }

        private static bool Fits(IMethodSymbol m) =>
            !m.IsStatic && m.ReturnsVoid && !m.IsGenericMethod
            && (m.Parameters.Length == 0 || m.Parameters.Length == 1 && m.Parameters[0].Type.ToDisplayString() == "PG.ObjectLink" && m.Parameters[0].RefKind == RefKind.None);
    }
}
