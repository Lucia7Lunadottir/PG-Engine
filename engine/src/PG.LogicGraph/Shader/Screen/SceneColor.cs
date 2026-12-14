namespace PG.LogicGraph.Shader;

public static partial class ScreenNodes
{
    /// <summary>Что позади, стекло, вода.</summary>
    public static readonly Construct SceneColor = new("Screen")
    {
        In = { ["Shift"] = "vec2" },
        Out = { ["RGB"] = "vec3" },
    };
}
