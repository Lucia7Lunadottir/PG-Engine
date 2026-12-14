namespace PG.LogicGraph.Constructs;

public static partial class Actions
{
    /// <summary>Вращать, поворачивать.</summary>
    public static readonly Construct Turn = new("Actions")
    {
        In = { ["Do"] = "flow", ["Degrees"] = "vector3" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Degrees"] = Field.Vec3(0, 90, 0),
        },
        Code = "transform.Rotate($Degrees * time.Delta);",
    };
}
