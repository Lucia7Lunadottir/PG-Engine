namespace PG.LogicGraph.Vfx;

public static partial class ShapeNodes
{
    /// <summary>Конус.</summary>
    public static readonly Construct Cone = new("Shape")
    {
        Out = { ["Position"] = "vec3", ["Direction"] = "vec3" },
        Fields =
        {
            ["Radius"] = Field.Float(0.5) with { Min = 0 },
            ["Angle"] = Field.Float(25) with { Min = 0, Max = 180 },
        },
    };
}
