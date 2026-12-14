namespace PG.LogicGraph.Vfx;

public static partial class FlowNodes
{
    /// <summary>Рождение: место, скорость, жизнь.</summary>
    public static readonly Construct Initialize = new("Flow")
    {
        In = { ["Particles"] = "particles", ["Position"] = "vec3", ["Velocity"] = "vec3", ["Lifetime"] = "float", ["Size"] = "float", ["Color"] = "vec3", ["Alpha"] = "float", ["Angle"] = "float", ["Spin"] = "float" },
        Out = { ["Particles"] = "particles" },
        Fields =
        {
            ["Lifetime"] = Field.Float(2) with { Min = 0 },
            ["Size"] = Field.Float(0.2) with { Min = 0 },
            ["Alpha"] = Field.Float(1) with { Min = 0, Max = 1 },
            ["Angle"] = Field.Float(0),
            ["Spin"] = Field.Float(0),
        },
    };
}
