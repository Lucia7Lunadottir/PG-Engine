namespace PG.LogicGraph.Shader;

public static partial class OutputNodes
{
    /// <summary>Поверхность, выход.</summary>
    public static readonly Construct Surface = new("Output")
    {
        In = { ["Color"] = "vec3", ["Normal"] = "vec3", ["Metallic"] = "float", ["Roughness"] = "float", ["Emission"] = "vec3", ["Alpha"] = "float", ["VertexOffset"] = "vec3" },
        Fields =
        {
            ["Style"] = Field.Enum("Lit") with { Options = ["Lit", "Toon", "Skin", "Cloth", "Hair", "Eye", "Unlit"] },
            ["Look"] = Field.Enum("Realistic") with { Options = ["Realistic", "Painted"], When = new() { ["Style"] = ["Hair", "Eye"] } },
            ["Color"] = Field.Color("#ffffff"),
            ["Metallic"] = Field.Float(0) with { Min = 0, Max = 1 },
            ["Roughness"] = Field.Float(0.6) with { Min = 0, Max = 1 },
            ["Emission"] = Field.Color("#ffffff"),
            ["EmissionPower"] = Field.Float(0) with { Min = 0 },
            ["Alpha"] = Field.Float(1) with { Min = 0, Max = 1 },
            ["Blend"] = Field.Enum("Opaque") with { Options = ["Opaque", "Cutout", "Transparent", "Additive"] },
            ["Cutoff"] = Field.Float(0.5) with { Min = 0, Max = 1, When = new() { ["Blend"] = ["Cutout"] } },
            ["TwoSided"] = Field.Bool(false),
            ["ScatterColor"] = Field.Color("#ff4d33") with { When = new() { ["Style"] = ["Skin", "Cloth"] } },
            ["ScatterPower"] = Field.Float(0.5) with { Min = 0, Max = 1, When = new() { ["Style"] = ["Skin", "Cloth"] } },
            ["HairShineColor"] = Field.Color("#ffffff") with { When = new() { ["Style"] = ["Hair"] } },
            ["HairShine"] = Field.Float(0.25) with { Min = 0, Max = 4, When = new() { ["Style"] = ["Hair"] } },
            ["HairShift"] = Field.Float(0.1) with { Min = -1, Max = 1, When = new() { ["Style"] = ["Hair"] } },
            ["HairSharpness"] = Field.Float(120) with { Min = 1, Max = 512, When = new() { ["Style"] = ["Hair"] } },
            ["HairSecondColor"] = Field.Color("#8ca6ff") with { When = new() { ["Style"] = ["Hair"] } },
            ["HairSecondShine"] = Field.Float(0.6) with { Min = 0, Max = 4, When = new() { ["Style"] = ["Hair"] } },
            ["HairSecondShift"] = Field.Float(-0.25) with { Min = -1, Max = 1, When = new() { ["Style"] = ["Hair"] } },
            ["HairSecondSharpness"] = Field.Float(40) with { Min = 1, Max = 512, When = new() { ["Style"] = ["Hair"] } },
            ["HairBacklight"] = Field.Float(1) with { Min = 0, Max = 20, When = new() { ["Style"] = ["Hair"] } },
            ["HairStrands"] = Field.Enum("V") with { Options = ["V", "U"], When = new() { ["Style"] = ["Hair"] } },
            ["IrisCenterU"] = Field.Float(0.5) with { Min = 0, Max = 1, When = new() { ["Style"] = ["Eye"] } },
            ["IrisCenterV"] = Field.Float(0.5) with { Min = 0, Max = 1, When = new() { ["Style"] = ["Eye"] } },
            ["IrisSize"] = Field.Float(0.25) with { Min = 0.001, Max = 1, When = new() { ["Style"] = ["Eye"] } },
            ["IrisDepth"] = Field.Float(0.3) with { Min = 0, Max = 2, When = new() { ["Style"] = ["Eye"] } },
            ["LimbalRing"] = Field.Float(0.5) with { Min = 0, Max = 1, When = new() { ["Style"] = ["Eye"] } },
            ["EyeShine"] = Field.Float(1) with { Min = 0, Max = 10, When = new() { ["Style"] = ["Eye"] } },
            ["Outline"] = Field.Float(0) with { Min = 0 },
            ["OutlineColor"] = Field.Color("#000000"),
            ["Stencil"] = Field.Enum("None") with { Options = ["None", "Write", "Inside", "Outside"] },
            ["StencilNumber"] = Field.Int(0) with { Min = 0, Max = 7, When = new() { ["Stencil"] = ["Write", "Inside", "Outside"] } },
            ["Tessellation"] = Field.Float(0) with { Min = 0, Max = 200 },
        },
    };
}
