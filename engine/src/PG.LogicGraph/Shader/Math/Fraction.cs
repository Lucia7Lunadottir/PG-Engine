namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Дробная часть, повтор.</summary>
    public static readonly Construct Fraction = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
