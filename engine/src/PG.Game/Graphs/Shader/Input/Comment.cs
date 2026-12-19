namespace PG;

public sealed partial class ShaderNodeGraph
{
    /// <summary>Рамка-комментарий, группа, C — вокруг выделенного.</summary>
    [Node(Category = "Input", Look = "frame")]
    public sealed class Comment : GraphNode
    {
        public string Text = "Комментарий";

        [Default("#8aadf4")]
        public Color Color;

        [Min(120f)]
        [Max(20000f)]
        public float Width = 400f;

        [Min(80f)]
        [Max(20000f)]
        public float Height = 240f;
    }
}
