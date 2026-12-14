namespace PG.LogicGraph.Shader;

public static partial class ScreenNodes
{
    /// <summary>Глубина воды, пена у берега.</summary>
    public static readonly Construct SceneDepth = new("Screen")
    {
        Out = { ["Meters"] = "float" },
    };
}
