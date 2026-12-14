namespace PG.LogicGraph.Shader;

public static partial class MathNodes
{
    /// <summary>Без знака, модуль.</summary>
    public static readonly Construct Abs = new("Math")
    {
        In = { ["X"] = "any" },
        Out = { ["Result"] = "any" },
        Fields =
        {
            ["X"] = Field.Float(0),
        },
    };
}
