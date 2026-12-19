namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Страница HTML: полоса прогресса.</summary>
    [Node(Category = "UI")]
    [LogicCode("Ui.SetProgress(\"%Selector\", $Value);")]
    public sealed class PageProgress : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        public string Selector = "#hp";

        [Input<float>]
        public float Value = 1f;
    }
}
