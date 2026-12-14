namespace PG.LogicGraph.Constructs;

public static partial class Animation
{
    /// <summary>Дотянуться до точки (IK).</summary>
    public static readonly Construct AnimReach = new("Animation")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Point"] = "vector3", ["Weight"] = "float" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Bone"] = Field.Text("HandR"),
            ["Weight"] = Field.Float(1) with { Min = 0, Max = 1 },
        },
        Code = "$Target.Get<Animator>().Reach(\"%Bone\", $Point, $Weight);",
    };
}
