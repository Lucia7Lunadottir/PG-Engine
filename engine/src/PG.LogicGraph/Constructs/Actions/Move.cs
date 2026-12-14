namespace PG.LogicGraph.Constructs;

public static partial class Actions
{
    /// <summary>Двигать, ехать.</summary>
    public static readonly Construct Move = new("Actions")
    {
        In = { ["Do"] = "flow", ["By"] = "vector3" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["By"] = Field.Vec3(0, 0, -1),
        },
        Code = "transform.Position += $By * time.Delta;",
    };
}
