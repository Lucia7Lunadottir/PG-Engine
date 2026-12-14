namespace PG.LogicGraph.Vfx;

public static partial class MathNodes
{
    /// <summary>Меньшее.</summary>
    public static readonly Construct Min = new("Math")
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
