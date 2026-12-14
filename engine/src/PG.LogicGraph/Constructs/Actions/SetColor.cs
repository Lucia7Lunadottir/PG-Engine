namespace PG.LogicGraph.Constructs;

public static partial class Actions
{
    /// <summary>Цвет материала.</summary>
    public static readonly Construct SetColor = new("Actions")
    {
        In = { ["Do"] = "flow", ["Color"] = "color" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Color"] = Field.Color("#ff8800"),
        },
        Code = "self.MeshRenderer.Material.Color = $Color;",
    };
}
