namespace PG.LogicGraph.Vfx;

public static partial class ForceNodes
{
    /// <summary>Случайная скорость.</summary>
    public static readonly Construct RandomVelocity = new("Force")
    {
        Out = { ["Velocity"] = "vec3" },
        Fields =
        {
            ["Min"] = Field.Vec3(-1, 2, -1),
            ["Max"] = Field.Vec3(1, 4, 1),
        },
    };
}
