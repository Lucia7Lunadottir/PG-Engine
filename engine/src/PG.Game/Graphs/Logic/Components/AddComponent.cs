namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Добавить компонент.</summary>
    [Node(Category = "Components")]
    [LogicCode("$Target.Add<%Component>();")]
    public sealed class AddComponent : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("components")]
        [Tooltip("компонент: встроенный, свой скрипт или другая логика")]
        public string Component = "Health";
    }
}
