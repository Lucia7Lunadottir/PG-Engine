namespace PG.LogicGraph.Vfx;

public static partial class FlowNodes
{
    /// <summary>Перегиб провода, точка.</summary>
    public static readonly Construct Reroute = new("Flow")
    {
        In = { ["In"] = "wire" },
        Out = { ["Out"] = "wire" },
        Look = "reroute",
    };
}
