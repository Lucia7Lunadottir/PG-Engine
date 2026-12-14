namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Направление взгляда, камера.</summary>
    public static readonly Construct ViewDirection = new("Input")
    {
        Out = { ["Direction"] = "vec3" },
    };
}
