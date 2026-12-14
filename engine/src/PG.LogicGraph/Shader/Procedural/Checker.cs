namespace PG.LogicGraph.Shader;

public static partial class ProceduralNodes
{
    /// <summary>Шахматка, клетки.</summary>
    public static readonly Construct Checker = new("Procedural")
    {
        In = { ["UV"] = "vec2", ["Scale"] = "float" },
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Scale"] = Field.Float(4) with { Min = 0 },
        },
    };
}
