namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Есть ли ключ в словаре.</summary>
    [Node(Category = "Maps")]
    [LogicExpression("%Name.ContainsKey($Key)")]
    public sealed class MapHas : GraphNode
    {
        [Output]
        public bool Result;

        [Kind("choice")]
        [ChoiceFrom("variables:map")]
        public string Name = "";

        [Input<string>]
        public string Key = "";
    }
}
