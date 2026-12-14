namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Степень.</summary>
    public static readonly Construct Power = new("Math")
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
