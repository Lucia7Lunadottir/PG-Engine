namespace PG.LogicGraph.Constructs;

public static partial class Animation
{
    /// <summary>Аниматор: число параметра.</summary>
    public static readonly Construct AnimSetFloat = new("Animation")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Value"] = "float" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Parameter"] = Field.Text("Move"),
            ["Value"] = Field.Float(1),
        },
        Code = "$Target.Get<Animator>().SetFloat(\"%Parameter\", $Value);",
    };
}
