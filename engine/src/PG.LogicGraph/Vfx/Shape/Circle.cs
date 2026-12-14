namespace PG.LogicGraph.Vfx;

public static partial class ShapeNodes
{
    /// <summary>Круг, кольцо.</summary>
    public static readonly Construct Circle = new("Shape")
    {
        Out = { ["Position"] = "vec3", ["Direction"] = "vec3" },
        Fields =
        {
            ["Radius"] = Field.Float(1) with { Min = 0 },
            ["Surface"] = Field.Bool(true),
        },
    };
}
