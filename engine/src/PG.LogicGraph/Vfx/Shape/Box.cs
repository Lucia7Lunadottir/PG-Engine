namespace PG.LogicGraph.Vfx;

public static partial class ShapeNodes
{
    /// <summary>Коробка.</summary>
    public static readonly Construct Box = new("Shape")
    {
        Out = { ["Position"] = "vec3" },
        Fields =
        {
            ["Size"] = Field.Vec3(1, 1, 1),
        },
    };
}
