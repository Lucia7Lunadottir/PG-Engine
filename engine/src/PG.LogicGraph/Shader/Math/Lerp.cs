namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Смешать, плавный переход.</summary>
    public static readonly Construct Lerp = new("Math")
    {
        In = { ["A"] = "any", ["B"] = "any", ["T"] = "float" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["A"] = Field.Float(0),
            ["B"] = Field.Float(1),
            ["T"] = Field.Float(0.5),
        },
    };
}
