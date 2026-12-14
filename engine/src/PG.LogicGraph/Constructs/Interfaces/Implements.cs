namespace PG.LogicGraph.Constructs;

public static partial class Interfaces
{
    /// <summary>Граф реализует интерфейс: каждый его метод — узел Method с тем же именем (жёлтые ещё не нарисованы).</summary>
    public static readonly Construct Implements = new("Interfaces")
    {
        Fields =
        {
            ["Interface"] = Field.Choice("IInteractable") with { Source = "interfaces", Tip = "интерфейс проекта (.pginterface)" },
        },
    };
}
