namespace PG.LogicGraph.Shader;

public static partial class TextureNodes
{
    /// <summary>Карта нормалей, рельеф.</summary>
    public static readonly Construct SampleNormal = new("Texture")
    {
        In = { ["Texture"] = "texture", ["UV"] = "vec2", ["Strength"] = "float" },
        Out = { ["Normal"] = "vec3" },
        Fields =
        {
            ["Strength"] = Field.Float(1) with { Min = 0 },
        },
    };
}
