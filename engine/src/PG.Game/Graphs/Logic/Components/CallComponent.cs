namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вызвать метод компонента.</summary>
    [Node(Category = "Components")]
    [LogicCode("$Target.CallComponent(\"%Component\", \"%Method\");")]
    public sealed class CallComponent : GraphNode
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
        [ChoiceFrom("component_methods:none")]
        [Tooltip("метод без значения: public void Open()")]
        public string Method = "";
    }
}
