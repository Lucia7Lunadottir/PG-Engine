namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Загрузить сохранённую игру.</summary>
    [Node(Category = "Scenes")]
    [LogicCode("SaveGame.Load($Slot); transform = self.Get<Transform>();")]
    public sealed class LoadGame : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        public string Slot = "save";
    }
}
