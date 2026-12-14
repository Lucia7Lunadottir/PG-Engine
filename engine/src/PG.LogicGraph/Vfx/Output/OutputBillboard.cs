namespace PG.LogicGraph.Vfx;

public static partial class OutputNodes
{
    /// <summary>Нарисовать квадратиками к камере.</summary>
    public static readonly Construct OutputBillboard = new("Output")
    {
        In = { ["Particles"] = "particles", ["Color"] = "vec3", ["Alpha"] = "float", ["Size"] = "float" },
        Fields =
        {
            ["Texture"] = Field.File("") with { Options = ["png", "jpg", "jpeg", "bmp", "tga"] },
            ["Blend"] = Field.Enum("Additive") with { Options = ["Additive", "Transparent"] },
            ["Glow"] = Field.Float(1) with { Min = 0 },
            ["Facing"] = Field.Enum("Camera") with { Options = ["Camera", "Horizontal"] },
            ["Stretch"] = Field.Float(0) with { Min = 0 },
        },
    };
}
