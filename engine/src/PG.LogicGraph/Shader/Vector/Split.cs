namespace PG.LogicGraph.Shader;

public static partial class VectorNodes
{
    /// <summary>Разобрать свою структуру на поля.</summary>
    public static readonly Construct Split = new("Vector")
    {
        In = { ["X"] = "vec3" },
        Out = { ["R"] = "float", ["G"] = "float", ["B"] = "float" },
    };
}
