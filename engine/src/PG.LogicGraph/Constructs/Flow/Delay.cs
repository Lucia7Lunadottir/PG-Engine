namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Подождать секунды, задержка.</summary>
    public static readonly Construct Delay = new("Flow")
    {
        In = { ["Do"] = "flow", ["Duration"] = "float" },
        Out = { ["Completed"] = "flow" },
        Fields =
        {
            ["Duration"] = Field.Float(1) with { Min = 0, Max = 3600 },
        },
    };
}
