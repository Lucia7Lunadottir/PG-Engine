namespace PG.LogicGraph.Shader;

public static partial class VectorNodes
{
    /// <summary>Скалярное произведение, угол.</summary>
    public static readonly Construct Dot = new("Vector")
    {
        In = { ["A"] = "vec3", ["B"] = "vec3" },
        Out = { ["Value"] = "float" },
    };
}
