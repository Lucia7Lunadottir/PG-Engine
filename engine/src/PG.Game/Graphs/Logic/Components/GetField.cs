namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Поле компонента, GetComponent.</summary>
    [Node(Category = "Components")]
    [LogicExpression("$Target.Get<%Component>().%Field")]
    public sealed class GetField : GraphNode
    {
        [Input]
        public ObjectLink Target;

        [Output]
        public AnyValue Value;

        [Kind("choice")]
        [ChoiceFrom("components")]
        [Tooltip("компонент: встроенный, свой скрипт или другая логика")]
        public string Component = "Health";

        [Kind("choice")]
        [ChoiceFrom("fields")]
        [Tooltip("поле выбранного компонента")]
        public string Field = "Value";
    }
}
