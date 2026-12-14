namespace PG.LogicGraph.Vfx;

public static partial class FlowNodes
{
    /// <summary>Убрать частицу.</summary>
    public static readonly Construct Kill = new("Flow")
    {
        In = { ["Particles"] = "particles", ["When"] = "float" },
        Out = { ["Particles"] = "particles" },
    };
}
