namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Цвет.</summary>
    public static readonly Construct Color = new("Input")
    {
        Out = { ["RGB"] = "vec3" },
        Fields =
        {
            ["Name"] = Field.Text(""),
            ["Color"] = Field.Color("#b48ce8"),
        },
    };
}
