namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вызвать метод компонента со значением.</summary>
    [Node(Category = "Components")]
    [LogicCode("$Target.CallComponent(\"%Component\", \"%Method\", $Value);")]
    public sealed class CallComponentWith : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("callable")]
        [Tooltip("компонент проекта с открытыми методами (public void …)")]
        public string Component = "";

        [Kind("choice")]
        [ChoiceFrom("component_methods:value")]
        [Tooltip("метод с одним значением: public void Hurt(float amount)")]
        public string Method = "";

        [Input<AnyValue>]
        public float Value;
    }
}
