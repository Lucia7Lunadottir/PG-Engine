namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Вычесть, минус.</summary>
    public static readonly Construct Subtract = new("Math")
    {
        In = { ["A"] = "any", ["B"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["A"] = Field.Float(0),
            ["B"] = Field.Float(0),
        },
    };
}
