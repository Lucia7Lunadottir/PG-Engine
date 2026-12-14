namespace PG.LogicGraph.Shader;

public static partial class TextureNodes
{
    /// <summary>Пока не работает.</summary>
    public static readonly Construct SampleVAT = new("Texture")
    {
        In = { ["Texture"] = "texture", ["Time"] = "float" },
        Out = { ["Offset"] = "vec3", ["Normal"] = "vec3" },
    };
}
