namespace PG.LogicGraph.Vfx;

public static partial class ForceNodes
{
    /// <summary>Тяжесть.</summary>
    public static readonly Construct Gravity = new("Force")
    {
        Out = { ["Force"] = "vec3" },
        Fields =
        {
            ["Value"] = Field.Vec3(0, -9.81, 0),
        },
    };
}
