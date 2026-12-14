namespace PG.LogicGraph.Vfx;

public static partial class ForceNodes
{
    /// <summary>Притянуть к точке.</summary>
    public static readonly Construct Attract = new("Force")
    {
        In = { ["Target"] = "vec3", ["Strength"] = "float" },
        Out = { ["Force"] = "vec3" },
        Fields =
        {
            ["Strength"] = Field.Float(5),
        },
    };
}
