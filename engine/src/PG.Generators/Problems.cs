using Microsoft.CodeAnalysis;

namespace PG.Generators
{
    /// <summary>Понятные ошибки для того, кто пишет игру.</summary>
    internal static class Problems
    {
        public static readonly DiagnosticDescriptor NotStatic = Make("PG001",
            "Система «{0}» должна быть public static void: иначе движок не сможет её вызвать");

        public static readonly DiagnosticDescriptor NoRef = Make("PG002",
            "Перед «{0}» напиши ref, если система его меняет, или in, если только читает");

        public static readonly DiagnosticDescriptor NotComponent = Make("PG003",
            "«{0}» — не компонент. Компонент — это public struct с пометкой : IComponent");

        public static readonly DiagnosticDescriptor TooMany = Make("PG004",
            "В системе «{0}» больше пяти компонентов. Раздели её на две");

        public static readonly DiagnosticDescriptor BadField = Make("PG005",
            "Поле «{0}» не видно в редакторе: подходят float, int, bool, string, Vector3, Color, enum, ObjectLink, ссылки на ассеты (PrefabLink, TimelineLink, AudioClipLink…) и GameEvent", DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor Hidden = Make("PG006",
            "«{0}» должен быть public, вместе с классом, внутри которого он лежит");

        public static readonly DiagnosticDescriptor NotPartial = Make("PG007",
            "Напиши «public partial struct {0}»: без слова partial движок не сможет вызвать его методы");

        public static readonly DiagnosticDescriptor OnlyContact = Make("PG008",
            "Contact бывает только у OnTriggerEnter, OnCollisionEnter и похожих методов, а AnimationEvent — только у OnAnimationEvent");

        private static DiagnosticDescriptor Make(string id, string text, DiagnosticSeverity severity = DiagnosticSeverity.Error) =>
            new DiagnosticDescriptor(id, "PG Engine", text, "PG", severity, isEnabledByDefault: true);
    }
}
