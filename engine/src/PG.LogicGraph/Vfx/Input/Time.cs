namespace PG.LogicGraph.Vfx;

public static partial class InputNodes
{
    /// <summary>Время, анимация.</summary>
    public static readonly Construct Time = new("Input")
    {
        Out = { ["Value"] = "float" },
    };
}
