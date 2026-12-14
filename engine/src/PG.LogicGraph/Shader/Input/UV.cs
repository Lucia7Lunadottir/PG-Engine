namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Координаты картинки.</summary>
    public static readonly Construct UV = new("Input")
    {
        Out = { ["UV"] = "vec2" },
    };
}
