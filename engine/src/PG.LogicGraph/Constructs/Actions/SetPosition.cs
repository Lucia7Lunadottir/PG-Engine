namespace PG.LogicGraph.Constructs;

public static partial class Actions
{
    /// <summary>Поставить, телепорт, место.</summary>
    public static readonly Construct SetPosition = new("Actions")
    {
        In = { ["Do"] = "flow", ["Position"] = "vector3" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Position"] = Field.Vec3(0, 0, 0),
        },
        Code = "transform.Position = $Position;",
    };
}
