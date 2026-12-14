namespace PG.LogicGraph.Shader;

public static partial class ProceduralNodes
{
    /// <summary>Ячейки, камни, трещины.</summary>
    public static readonly Construct Voronoi = new("Procedural")
    {
        In = { ["UV"] = "vec2", ["Scale"] = "float", ["Randomness"] = "float" },
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Scale"] = Field.Float(5) with { Min = 0 },
            ["Randomness"] = Field.Float(1) with { Min = 0, Max = 1 },
        },
    };
}
