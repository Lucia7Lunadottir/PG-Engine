namespace PG.LogicGraph.Vfx;

public static partial class MathNodes
{
    /// <summary>Длина 1, нормализовать.</summary>
    public static readonly Construct Normalize = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
    };
}
