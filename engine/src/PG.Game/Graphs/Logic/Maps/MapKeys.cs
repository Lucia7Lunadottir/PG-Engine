namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Все ключи словаря.</summary>
    [Node(Category = "Maps")]
    [LogicExpression("PgValue.Keys(%Name)")]
    [LogicItems("any")]
    public sealed class MapKeys : GraphNode
    {
        [Output]
        public ValueList Value;

        [Kind("choice")]
        [ChoiceFrom("variables:map")]
        [Tooltip("все ключи массивом (новый массив — не каждый кадр)")]
        public string Name = "";
    }
}
