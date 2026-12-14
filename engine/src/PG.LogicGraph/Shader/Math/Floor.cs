namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Округлить вниз.</summary>
    public static readonly Construct Floor = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
