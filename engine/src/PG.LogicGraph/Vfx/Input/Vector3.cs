namespace PG.LogicGraph.Vfx;

public static partial class InputNodes
{
    /// <summary>Три числа.</summary>
    public static readonly Construct Vector3 = new("Input")
    {
        Out = { ["Value"] = "vec3" },
        Fields =
        {
            ["Value"] = Field.Vec3(0, 0, 0),
            ["Name"] = Field.Text(""),
        },
    };
}
