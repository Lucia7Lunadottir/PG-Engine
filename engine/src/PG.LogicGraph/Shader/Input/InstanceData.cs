namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Числа копии из MeshInstances, буфер.</summary>
    public static readonly Construct InstanceData = new("Input")
    {
        Out = { ["RGB"] = "vec3", ["X"] = "float", ["Y"] = "float", ["Z"] = "float", ["W"] = "float" },
    };
}
