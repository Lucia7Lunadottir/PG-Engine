namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Страница HTML: текст элемента.</summary>
    [Node(Category = "UI")]
    [LogicCode("Ui.SetText(\"%Selector\", ($Text).ToString());")]
    public sealed class PageText : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        public string Selector = "#title";

        [Input<AnyValue>]
        [TextArea]
        public string Text = "Привет";
    }
}
