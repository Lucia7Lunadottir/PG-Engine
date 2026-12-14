namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Перегиб провода, точка.</summary>
    public static readonly Construct Reroute = new("Flow")
    {
        In = { ["In"] = "wire" },
        Out = { ["Out"] = "wire" },
        Expr = "$In",
        Look = "reroute",
    };
}
