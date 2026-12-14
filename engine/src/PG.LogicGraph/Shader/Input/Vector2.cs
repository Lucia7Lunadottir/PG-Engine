namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Два числа.</summary>
    public static readonly Construct Vector2 = new("Input")
    {
        Out = { ["Value"] = "vec2" },
        Fields =
        {
            ["X"] = Field.Float(0),
            ["Y"] = Field.Float(0),
        },
    };
}
