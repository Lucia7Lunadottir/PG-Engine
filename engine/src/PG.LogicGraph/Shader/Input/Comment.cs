namespace PG.LogicGraph.Shader;

public static partial class InputNodes
{
    /// <summary>Рамка-комментарий, группа, C — вокруг выделенного.</summary>
    public static readonly Construct Comment = new("Input")
    {
        Fields =
        {
            ["Text"] = Field.Text("Комментарий"),
            ["Color"] = Field.Color("#8aadf4"),
            ["Width"] = Field.Float(400) with { Min = 120, Max = 20000 },
            ["Height"] = Field.Float(240) with { Min = 80, Max = 20000 },
        },
        Look = "frame",
    };
}
