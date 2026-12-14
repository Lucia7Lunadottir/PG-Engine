namespace PG.LogicGraph.Shader;

public static partial class TextureNodes
{
    /// <summary>Повтор и прокрутка картинки.</summary>
    public static readonly Construct Tiling = new("Texture")
    {
        In = { ["UV"] = "vec2", ["X"] = "float", ["Y"] = "float", ["ScrollX"] = "float", ["ScrollY"] = "float" },
        Out = { ["UV"] = "vec2" },
        Fields =
        {
            ["X"] = Field.Float(1),
            ["Y"] = Field.Float(1),
            ["ScrollX"] = Field.Float(0),
            ["ScrollY"] = Field.Float(0),
        },
    };
}
