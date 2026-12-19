namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Сколько ключей в словаре.</summary>
    [Node(Category = "Maps")]
    [LogicExpression("(float)%Name.Count")]
    public sealed class MapCount : GraphNode
    {
        [Output]
        public float Result;

        [Kind("choice")]
        [ChoiceFrom("variables:map")]
        public string Name = "";
    }
}
