namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Страница HTML: показать или спрятать.</summary>
    [Node(Category = "UI")]
    [LogicCode("Ui.Show(\"%Selector\", $Show);")]
    public sealed class PageShow : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        public string Selector = ".menu";

        [Input<bool>]
        public bool Show = true;
    }
}
