namespace PG.LogicGraph.Constructs;

public static partial class Animation
{
    /// <summary>Аниматор: триггер.</summary>
    public static readonly Construct AnimSetTrigger = new("Animation")
    {
        In = { ["Do"] = "flow", ["Target"] = "object" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Parameter"] = Field.Text("Jump"),
        },
        Code = "$Target.Get<Animator>().SetTrigger(\"%Parameter\");",
    };
}
