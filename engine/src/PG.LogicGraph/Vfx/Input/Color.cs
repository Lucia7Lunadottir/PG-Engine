namespace PG.LogicGraph.Vfx;

public static partial class InputNodes
{
    /// <summary>Цвет.</summary>
    public static readonly Construct Color = new("Input")
    {
        Out = { ["RGB"] = "vec3" },
        Fields =
        {
            ["Color"] = Field.Color("#ffb86c"),
            ["Name"] = Field.Text(""),
        },
    };
}
