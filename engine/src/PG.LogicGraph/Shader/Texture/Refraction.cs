namespace PG.LogicGraph.Shader;

public static partial class TextureNodes
{
    /// <summary>Преломление, глаз, лёд, стекло, IOR.</summary>
    public static readonly Construct Refraction = new("Texture")
    {
        In = { ["UV"] = "vec2", ["Depth"] = "float", ["IOR"] = "float" },
        Out = { ["UV"] = "vec2" },
        Fields =
        {
            ["Depth"] = Field.Float(0.05),
            ["IOR"] = Field.Float(1.33) with { Min = 1, Max = 3 },
        },
    };
}
