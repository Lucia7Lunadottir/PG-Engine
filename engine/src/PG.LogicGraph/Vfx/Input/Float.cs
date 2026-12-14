namespace PG.LogicGraph.Vfx;

public static partial class InputNodes
{
    /// <summary>Число.</summary>
    public static readonly Construct Float = new("Input")
    {
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Value"] = Field.Float(1),
            ["Name"] = Field.Text(""),
        },
    };
}
