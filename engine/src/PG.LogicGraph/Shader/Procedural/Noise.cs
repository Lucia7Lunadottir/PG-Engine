namespace PG.LogicGraph.Shader;

public static partial class ProceduralNodes
{
    /// <summary>Шум, облака.</summary>
    public static readonly Construct Noise = new("Procedural")
    {
        In = { ["UV"] = "vec2", ["Scale"] = "float", ["Detail"] = "float", ["Roughness"] = "float", ["Contrast"] = "float" },
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Scale"] = Field.Float(10) with { Min = 0 },
            ["Detail"] = Field.Float(1) with { Min = 1, Max = 8 },
            ["Roughness"] = Field.Float(0.5) with { Min = 0, Max = 1 },
            ["Contrast"] = Field.Float(1) with { Min = 0 },
        },
    };
}
