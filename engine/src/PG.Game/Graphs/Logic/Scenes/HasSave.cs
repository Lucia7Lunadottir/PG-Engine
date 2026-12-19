namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Есть ли сохранение.</summary>
    [Node(Category = "Scenes")]
    [LogicExpression("SaveGame.Has($Slot)")]
    public sealed class HasSave : GraphNode
    {
        [Output]
        public bool Result;

        [Tooltip("есть ли сохранение — для кнопки «Продолжить»")]
        public string Slot = "save";
    }
}
