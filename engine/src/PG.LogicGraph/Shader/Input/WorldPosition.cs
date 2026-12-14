namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Место в мире, позиция.</summary>
    public static readonly Construct WorldPosition = new("Input")
    {
        Out = { ["Position"] = "vec3" },
    };
}
