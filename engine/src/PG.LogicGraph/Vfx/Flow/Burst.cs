namespace PG.LogicGraph.Vfx;

public static partial class FlowNodes
{
    /// <summary>Источник: залп, взрыв.</summary>
    public static readonly Construct Burst = new("Flow")
    {
        Out = { ["Particles"] = "particles" },
        Fields =
        {
            ["Count"] = Field.Int(50) with { Min = 1, Max = 500000 },
            ["Every"] = Field.Float(1) with { Min = 0 },
            ["Capacity"] = Field.Int(5000) with { Min = 1, Max = 500000 },
            ["Space"] = Field.Enum("World") with { Options = ["World", "Local"] },
            ["Bounds"] = Field.Float(20) with { Min = 0.1 },
            ["Event"] = Field.Text(""),
        },
    };
}
