namespace PG.LogicGraph.Constructs;

public static partial class Animation
{
    /// <summary>Смотреть на точку (кость).</summary>
    public static readonly Construct AnimLookAt = new("Animation")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Point"] = "vector3", ["Weight"] = "float" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Bone"] = Field.Text("Head"),
            ["Weight"] = Field.Float(1) with { Min = 0, Max = 1 },
        },
        Code = "$Target.Get<Animator>().LookAt(\"%Bone\", $Point, $Weight);",
    };
}
