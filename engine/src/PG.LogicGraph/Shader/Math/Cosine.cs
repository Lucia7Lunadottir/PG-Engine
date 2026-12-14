namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Косинус, волна.</summary>
    public static readonly Construct Cosine = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
