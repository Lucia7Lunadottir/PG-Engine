namespace PG.LogicGraph.Vfx;

public static partial class FlowNodes
{
    /// <summary>Каждый кадр: силы, тяжесть, торможение.</summary>
    public static readonly Construct Update = new("Flow")
    {
        In = { ["Particles"] = "particles", ["Force"] = "vec3", ["Drag"] = "float", ["Velocity"] = "vec3", ["Position"] = "vec3", ["Color"] = "vec3", ["Alpha"] = "float", ["Size"] = "float" },
        Out = { ["Particles"] = "particles" },
        Fields =
        {
            ["Gravity"] = Field.Float(0),
            ["Drag"] = Field.Float(0) with { Min = 0 },
        },
    };
}
