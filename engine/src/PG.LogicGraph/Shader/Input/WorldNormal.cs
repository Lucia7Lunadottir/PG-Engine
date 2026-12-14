namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Нормаль, куда смотрит поверхность.</summary>
    public static readonly Construct WorldNormal = new("Input")
    {
        Out = { ["Normal"] = "vec3" },
    };
}
