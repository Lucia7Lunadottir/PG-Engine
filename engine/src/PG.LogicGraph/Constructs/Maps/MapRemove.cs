namespace PG.LogicGraph.Constructs;

public static partial class Maps
{
    /// <summary>Убрать ключ из словаря.</summary>
    public static readonly Construct MapRemove = new("Maps")
    {
        In = { ["Do"] = "flow", ["Key"] = "string" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Name"] = Field.Choice("") with { Source = "variables:map" },
            ["Key"] = Field.Text(""),
        },
        Code = "%Name.Remove($Key);",
    };
}
