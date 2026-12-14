namespace PG.LogicGraph.Vfx;

public static partial class OverLifeNodes
{
    /// <summary>Цвет по жизни.</summary>
    public static readonly Construct Gradient = new("Over life")
    {
        In = { ["T"] = "float" },
        Out = { ["RGB"] = "vec3", ["Alpha"] = "float" },
        Fields =
        {
            ["Colors"] = Field.Gradient(new object[] { 0, "#ffcc66", 0 }, new object[] { 0.08, "#ffc460", 1 }, new object[] { 0.85, "#ff4a1a", 0.6 }, new object[] { 1, "#ff330d", 0 }),
        },
    };
}
