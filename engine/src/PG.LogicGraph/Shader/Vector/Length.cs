namespace PG.LogicGraph.Shader;

public static partial class VectorNodes
{
    /// <summary>Длина массива.</summary>
    public static readonly Construct Length = new("Vector")
    {
        In = { ["X"] = "vec3" },
        Out = { ["Value"] = "float" },
    };
}
