namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Ограничить от 0 до 1.</summary>
    public static readonly Construct Saturate = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
