namespace PG.LogicGraph.Vfx;

public static partial class VectorNodes
{
    /// <summary>Векторное произведение.</summary>
    public static readonly Construct Cross = new("Vector")
    {
        In = { ["A"] = "vec3", ["B"] = "vec3" },
        Out = { ["Value"] = "vec3" },
    };
}
