namespace PG.LogicGraph.Vfx;

public static partial class FlowNodes
{
    /// <summary>Создать копию префаба, Instantiate.</summary>
    public static readonly Construct Spawn = new("Flow")
    {
        In = { ["Rate"] = "float" },
        Out = { ["Particles"] = "particles" },
        Fields =
        {
            ["Rate"] = Field.Float(100) with { Min = 0 },
            ["Loop"] = Field.Bool(true),
            ["Duration"] = Field.Float(5) with { Min = 0.01, When = new() { ["Loop"] = [false] } },
            ["Capacity"] = Field.Int(5000) with { Min = 1, Max = 500000 },
            ["Space"] = Field.Enum("World") with { Options = ["World", "Local"] },
            ["Bounds"] = Field.Float(20) with { Min = 0.1 },
            ["Event"] = Field.Text(""),
        },
    };
}
