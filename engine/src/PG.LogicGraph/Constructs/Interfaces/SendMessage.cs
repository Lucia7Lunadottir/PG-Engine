namespace PG.LogicGraph.Constructs;

public static partial class Interfaces
{
    /// <summary>Вызвать метод интерфейса у объекта.</summary>
    public static readonly Construct SendMessage = new("Interfaces")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Interface"] = Field.Choice("IInteractable") with { Source = "interfaces", Tip = "интерфейс проекта (.pginterface)" },
            ["Method"] = Field.Choice("Interact") with { Source = "interface_methods", Tip = "метод выбранного интерфейса" },
        },
    };
}
