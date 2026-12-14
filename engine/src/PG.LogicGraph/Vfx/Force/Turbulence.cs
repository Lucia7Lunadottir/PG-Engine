namespace PG.LogicGraph.Vfx;

public static partial class ForceNodes
{
    /// <summary>Вихри, ветер.</summary>
    public static readonly Construct Turbulence = new("Force")
    {
        In = { ["Strength"] = "float" },
        Out = { ["Force"] = "vec3" },
        Fields =
        {
            ["Strength"] = Field.Float(1),
            ["Scale"] = Field.Float(1) with { Min = 0 },
            ["Speed"] = Field.Float(1),
        },
    };
}
