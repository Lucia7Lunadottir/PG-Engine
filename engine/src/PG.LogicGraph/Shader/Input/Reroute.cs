namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Перегиб провода, точка.</summary>
    public static readonly Construct Reroute = new("Input")
    {
        In = { ["In"] = "wire" },
        Out = { ["Out"] = "wire" },
        Look = "reroute",
    };
}
