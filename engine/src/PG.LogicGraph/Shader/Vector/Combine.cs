namespace PG.LogicGraph.Shader;

public static partial class VectorNodes
{
    /// <summary>Собрать из R, G, B.</summary>
    public static readonly Construct Combine = new("Vector")
    {
        In = { ["R"] = "float", ["G"] = "float", ["B"] = "float" },
        Out = { ["RGB"] = "vec3", ["RG"] = "vec2" },
        Fields =
        {
            ["R"] = Field.Float(0),
            ["G"] = Field.Float(0),
            ["B"] = Field.Float(0),
        },
    };
}
