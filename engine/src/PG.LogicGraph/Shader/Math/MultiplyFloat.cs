namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Умножить числа.</summary>
    public static readonly Construct MultiplyFloat = new("Math")
    {
        In = { ["A"] = "float", ["B"] = "float" },
        Out = { ["Result"] = "float" },
        Fields =
        {
            ["A"] = Field.Float(1),
            ["B"] = Field.Float(1),
        },
    };
}
