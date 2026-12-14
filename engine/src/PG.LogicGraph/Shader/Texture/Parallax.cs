namespace PG.LogicGraph.Shader;

public static partial class TextureNodes
{
    /// <summary>Рельеф с глубиной: кирпич, камни, POM.</summary>
    public static readonly Construct Parallax = new("Texture")
    {
        In = { ["Texture"] = "texture", ["UV"] = "vec2", ["Depth"] = "float", ["Steps"] = "float" },
        Out = { ["UV"] = "vec2" },
        Fields =
        {
            ["Depth"] = Field.Float(0.1) with { Min = 0 },
            ["Steps"] = Field.Float(24) with { Min = 4, Max = 64 },
        },
    };
}
