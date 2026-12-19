namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Есть ли компонент, GetComponent.</summary>
    [Node(Category = "Components")]
    [LogicExpression("$Target.Has<%Component>()")]
    public sealed class HasComponent : GraphNode
    {
        [Input]
        public ObjectLink Target;

        [Output]
        public bool Result;

        [Kind("choice")]
        [ChoiceFrom("components")]
        [Tooltip("компонент: встроенный, свой скрипт или другая логика")]
        public string Component = "Health";
    }
}
