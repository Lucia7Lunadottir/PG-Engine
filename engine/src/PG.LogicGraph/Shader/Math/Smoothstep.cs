namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Мягкий порог.</summary>
    public static readonly Construct Smoothstep = new("Math")
    {
        In = { ["X"] = "any", ["Min"] = "any", ["Max"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
            ["Min"] = Field.Float(0),
            ["Max"] = Field.Float(1),
        },
    };
}
