namespace PG.LogicGraph.Shader;

public static partial class ProceduralNodes
{
    /// <summary>Край, ободок, контур.</summary>
    public static readonly Construct Fresnel = new("Procedural")
    {
        In = { ["Power"] = "float" },
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Power"] = Field.Float(3) with { Min = 0 },
        },
    };
}
