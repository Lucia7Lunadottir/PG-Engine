namespace PG.LogicGraph.Shader;

public static partial class VectorNodes
{
    /// <summary>Расстояние.</summary>
    public static readonly Construct Distance = new("Vector")
    {
        In = { ["A"] = "vec3", ["B"] = "vec3" },
        Out = { ["Value"] = "float" },
    };
}
