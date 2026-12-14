namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Число.</summary>
    public static readonly Construct Float = new("Input")
    {
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Name"] = Field.Text(""),
            ["Value"] = Field.Float(1),
        },
    };
}
