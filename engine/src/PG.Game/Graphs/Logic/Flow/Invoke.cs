namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вызвать событие.</summary>
    [Node(Category = "Flow")]
    [LogicCode("%Name.Invoke();")]
    public sealed class Invoke : GraphNode
    {
        [Input]
        public Flow Do;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("variables:Event")]
        [Tooltip("переменная типа Event этого графа")]
        public string Name = "OnPressed";
    }
}
