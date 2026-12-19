namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Убрать ключ из словаря.</summary>
    [Node(Category = "Maps")]
    [LogicCode("%Name.Remove($Key);")]
    public sealed class MapRemove : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables:map")]
        public string Name = "";

        [Input<string>]
        public string Key = "";
    }
}
