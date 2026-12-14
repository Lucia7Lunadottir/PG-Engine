namespace PG.LogicGraph.Vfx;

public static partial class ShapeNodes
{
    /// <summary>Шар.</summary>
    public static readonly Construct Sphere = new("Shape")
    {
        Out = { ["Position"] = "vec3", ["Direction"] = "vec3" },
        Fields =
        {
            ["Radius"] = Field.Float(1) with { Min = 0 },
            ["Surface"] = Field.Bool(false),
        },
    };
}
