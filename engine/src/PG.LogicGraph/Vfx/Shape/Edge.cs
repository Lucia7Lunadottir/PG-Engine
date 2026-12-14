namespace PG.LogicGraph.Vfx;

public static partial class ShapeNodes
{
    /// <summary>Линия, отрезок.</summary>
    public static readonly Construct Edge = new("Shape")
    {
        Out = { ["Position"] = "vec3" },
        Fields =
        {
            ["Length"] = Field.Float(2) with { Min = 0 },
        },
    };
}
