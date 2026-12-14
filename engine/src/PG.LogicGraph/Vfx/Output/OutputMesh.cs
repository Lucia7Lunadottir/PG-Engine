namespace PG.LogicGraph.Vfx;

public static partial class OutputNodes
{
    /// <summary>Нарисовать моделями.</summary>
    public static readonly Construct OutputMesh = new("Output")
    {
        In = { ["Particles"] = "particles", ["Color"] = "vec3", ["Alpha"] = "float", ["Size"] = "float" },
        Fields =
        {
            ["Model"] = Field.File("") with { Options = ["glb", "gltf"] },
            ["Blend"] = Field.Enum("Additive") with { Options = ["Additive", "Transparent"] },
            ["Glow"] = Field.Float(1) with { Min = 0 },
        },
    };
}
