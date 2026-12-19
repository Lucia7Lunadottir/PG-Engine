using System.Numerics;

namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Переменная, поле в свойствах.</summary>
    [Node(Category = "Values")]
    [LogicExpression("%Name")]
    [LogicVariable]
    public sealed class Variable : GraphNode
    {
        [Output]
        public AnyValue Value;

        public string Name = "Speed";

        [Kind("choice")]
        [ChoiceFrom("types")]
        [Choice("float", "bool", "Vector3", "Color", "Text", "Object", "Event", "Prefab", "float[]", "bool[]", "Text[]", "Vector3[]", "Object[]")]
        [Tooltip("что хранит: число, текст, объект, массив, словарь Text→… или свой тип (перечисление, структура)")]
        public string Type = "float";

        [ShowIf("Type", "float")]
        public float Float = 2f;

        [ShowIf("Type", "bool")]
        public bool Bool;

        [ShowIf("Type", "Vector3")]
        public Vector3 Vector;

        [ShowIf("Type", "Color")]
        [Default("#ffffff")]
        public Color Color;

        [ShowIf("Type", "Text")]
        [TextArea]
        public string Text = "";
    }
}
