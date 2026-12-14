namespace PG.LogicGraph.Constructs;

public static partial class Events
{
    /// <summary>Кнопка нажата, управление.</summary>
    public static readonly Construct OnButton = new("Events")
    {
        Out = { ["Do"] = "flow" },
        Fields =
        {
            ["Action"] = Field.Choice("Jump") with { Source = "actions", Tip = "действие из «Управления»" },
            ["When"] = Field.Enum("Pressed") with { Options = ["Pressed", "Released", "Held"] },
        },
        Event = "button",
    };
}
