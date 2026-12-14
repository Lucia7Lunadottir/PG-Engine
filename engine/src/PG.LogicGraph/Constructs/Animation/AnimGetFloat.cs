namespace PG.LogicGraph.Constructs;

public static partial class Animation
{
    /// <summary>Аниматор: прочитать параметр.</summary>
    public static readonly Construct AnimGetFloat = new("Animation")
    {
        In = { ["Target"] = "object" },
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Parameter"] = Field.Text("Move"),
        },
        Expr = "$Target.Get<Animator>().GetFloat(\"%Parameter\")",
    };
}
