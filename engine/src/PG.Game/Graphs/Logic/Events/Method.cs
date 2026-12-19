namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Свой метод, функция: можно выбрать в событии.</summary>
    [Node(Category = "Events")]
    [LogicEvent("method")]
    public sealed class Method : GraphNode
    {
        [Output]
        public Flow Do;

        public string Name = "Open";

        [Tooltip("что метод принимает: сколько угодно значений, у каждого имя и тип — станут выходами узла")]
        public MethodParameter[] Params = [];

        [Kind("choice")]
        [ChoiceFrom("value_types:none")]
        [Choice("none", "float", "bool", "Text", "Vector3", "Color", "Object", "float[]", "bool[]", "Text[]", "Vector3[]", "Object[]")]
        [Tooltip("что метод отдаёт обратно: узел Return с Value")]
        public string Returns = "none";

        [Kind("hidden")]
        public string Takes = "none";

        /// <summary>Одно значение, которое принимает метод: имя и тип — станет выходом узла.</summary>
        public sealed class MethodParameter
        {
            public string Name = "Value";

            [Kind("choice")]
            [ChoiceFrom("value_types")]
            [Choice("float", "bool", "Text", "Vector3", "Color", "Object", "float[]", "bool[]", "Text[]", "Vector3[]", "Object[]")]
            public string Type = "float";
        }
    }
}
