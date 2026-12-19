namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Что угодно — текстом (число — с нужными знаками).</summary>
    [Node(Category = "Values")]
    [LogicExpression("PgValue.Text((object)($Value), %Digits)")]
    public sealed class ToText : GraphNode
    {
        [Input]
        public AnyValue Value;

        [Output]
        public string Text = "";

        [Min(0f)]
        [Max(9f)]
        [Tooltip("сколько знаков после запятой у чисел")]
        public int Digits = 2;
    }
}
