namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Реализует ли объект интерфейс.</summary>
    [Node(Category = "Interfaces")]
    [LogicExpression("$Target.Implements(\"%Interface\")")]
    public sealed class DoesImplementInterface : GraphNode
    {
        [Input]
        public ObjectLink Target;

        [Output]
        public bool Result;

        [Kind("choice")]
        [ChoiceFrom("interfaces")]
        [Tooltip("интерфейс проекта (.pginterface)")]
        public string Interface = "IInteractable";
    }
}
