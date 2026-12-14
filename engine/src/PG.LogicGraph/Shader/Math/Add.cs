namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Сложить, плюс.</summary>
    public static readonly Construct Add = new("Math")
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
