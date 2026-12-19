namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Граф реализует интерфейс: каждый его метод — узел Method с тем же именем (жёлтые ещё не нарисованы).</summary>
    [Node(Category = "Interfaces")]
    public sealed class Implements : GraphNode
    {
        [Kind("choice")]
        [ChoiceFrom("interfaces")]
        [Tooltip("интерфейс проекта (.pginterface)")]
        public string Interface = "IInteractable";
    }
}
