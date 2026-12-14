namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Синус, волна.</summary>
    public static readonly Construct Sine = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
