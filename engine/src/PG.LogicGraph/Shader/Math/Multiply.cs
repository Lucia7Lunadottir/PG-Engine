namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Умножить.</summary>
    public static readonly Construct Multiply = new("Math")
    {
        In = { ["A"] = "any", ["B"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["A"] = Field.Float(1),
            ["B"] = Field.Float(1),
        },
    };
}
