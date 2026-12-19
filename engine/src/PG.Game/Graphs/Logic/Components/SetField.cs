namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Записать поле компонента.</summary>
    [Node(Category = "Components")]
    [LogicCode("{ var part = $Target.Get<%Component>(); part.%Field = $Value; $Target.Set(part); }")]
    public sealed class SetField : GraphNode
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

        [Kind("choice")]
        [ChoiceFrom("fields")]
        [Tooltip("поле выбранного компонента")]
        public string Field = "Value";

        [Input<AnyValue>]
        public float Value;
    }
}
