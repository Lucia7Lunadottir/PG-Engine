namespace PG.LogicGraph.Vfx;

public static partial class OverLifeNodes
{
    /// <summary>Кривая по жизни.</summary>
    public static readonly Construct Curve = new("Over life")
    {
        In = { ["T"] = "float" },
        Out = { ["Value"] = "float" },
        Fields =
        {
            ["Points"] = Field.Ramp(new object[] { 0, 1 }, new object[] { 1, 0 }),
        },
    };
}
