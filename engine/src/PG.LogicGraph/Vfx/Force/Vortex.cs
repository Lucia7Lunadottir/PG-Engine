namespace PG.LogicGraph.Vfx;

public static partial class ForceNodes
{
    /// <summary>Воронка, смерч.</summary>
    public static readonly Construct Vortex = new("Force")
    {
        In = { ["Strength"] = "float", ["Center"] = "vec3" },
        Out = { ["Force"] = "vec3" },
        Fields =
        {
            ["Strength"] = Field.Float(5),
            ["Pull"] = Field.Float(1),
        },
    };
}
