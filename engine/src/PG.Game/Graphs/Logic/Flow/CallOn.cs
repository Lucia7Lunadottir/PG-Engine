namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Вызвать метод логики или скрипта другого объекта: сколько угодно значений и результат.</summary>
    [Node(Category = "Flow")]
    public sealed class CallOn : GraphNode
    {
        [Input]
        public Flow Do;

        [Input]
        public ObjectLink Target;

        [Output]
        public Flow Then;

        [Kind("choice")]
        [ChoiceFrom("logics")]
        [Tooltip("логика или скрипт (компонент) того объекта")]
        public string Logic = "";

        [Kind("choice")]
        [ChoiceFrom("foreign_methods")]
        [Tooltip("метод: сколько угодно значений и результат (у скрипта — любой public-метод)")]
        public string Method = "";
    }
}
