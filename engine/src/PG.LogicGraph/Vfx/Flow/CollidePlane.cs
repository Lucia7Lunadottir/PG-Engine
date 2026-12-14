namespace PG.LogicGraph.Vfx;

public static partial class FlowNodes
{
    /// <summary>Удар о пол.</summary>
    public static readonly Construct CollidePlane = new("Flow")
    {
        In = { ["Particles"] = "particles" },
        Out = { ["Particles"] = "particles" },
        Fields =
        {
            ["Height"] = Field.Float(0),
            ["Bounce"] = Field.Float(0.4) with { Min = 0, Max = 1 },
            ["Friction"] = Field.Float(0.2) with { Min = 0, Max = 1 },
            ["Kill"] = Field.Bool(false),
        },
    };
}
