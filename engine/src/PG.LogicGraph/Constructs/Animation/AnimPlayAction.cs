namespace PG.LogicGraph.Constructs;

public static partial class Animation
{
    /// <summary>Аниматор: действие 1–3.</summary>
    public static readonly Construct AnimPlayAction = new("Animation")
    {
        In = { ["Do"] = "flow", ["Target"] = "object" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Action"] = Field.Int(1) with { Min = 1, Max = 3 },
        },
        Code = "{ var animator = $Target.Get<Animator>(); animator.Play((int)%Action); $Target.Set(animator); }",
    };
}
