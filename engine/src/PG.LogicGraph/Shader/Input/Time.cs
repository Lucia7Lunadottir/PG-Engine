namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Время, анимация.</summary>
    public static readonly Construct Time = new("Input")
    {
        Out = { ["Time"] = "float" },
    };
}
