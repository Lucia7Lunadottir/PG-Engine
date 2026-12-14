namespace PG.LogicGraph.Constructs;

public static partial class Flow
{
    /// <summary>Прервать цикл.</summary>
    public static readonly Construct Break = new("Flow")
    {
        In = { ["Do"] = "flow" },
        Code = "break;",
    };
}
