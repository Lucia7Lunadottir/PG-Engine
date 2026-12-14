namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Наоборот, инверсия.</summary>
    public static readonly Construct OneMinus = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
