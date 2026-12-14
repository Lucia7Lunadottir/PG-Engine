namespace PG.LogicGraph.Constructs;

public static partial class Animation
{
    /// <summary>Аниматор: галочка параметра.</summary>
    public static readonly Construct AnimSetBool = new("Animation")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Value"] = "bool" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Parameter"] = Field.Text("Grounded"),
            ["Value"] = Field.Bool(true),
        },
        Code = "$Target.Get<Animator>().SetBool(\"%Parameter\", $Value);",
    };
}
