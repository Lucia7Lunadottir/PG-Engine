namespace PG.LogicGraph.Shader;

public static partial class TextureNodes
{
    /// <summary>Цвет из картинки, текстура.</summary>
    public static readonly Construct SampleTexture = new("Texture")
    {
        In = { ["Texture"] = "texture", ["UV"] = "vec2" },
        Out = { ["RGB"] = "vec3", ["Alpha"] = "float" },
    };
}
