namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Сменить знак.</summary>
    public static readonly Construct Negate = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
