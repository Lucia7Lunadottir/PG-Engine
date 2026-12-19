namespace PG;

public sealed partial class LogicNodeGraph
{
    /// <summary>Разобрать свою структуру на поля; у данных — прочитать поля файла .pgdata.</summary>
    [Node(Category = "Types")]
    public sealed class Split : GraphNode
    {
        [Input]
        public AnyValue Value;

        [Kind("choice")]
        [ChoiceFrom("splittable")]
        [Tooltip("своя структура или данные (.pgdata): выход на каждое поле")]
        public string Type = "";
    }
}
