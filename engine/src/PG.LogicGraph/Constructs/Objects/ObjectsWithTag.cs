namespace PG.LogicGraph.Constructs;

public static partial class Objects
{
    /// <summary>Объекты с меткой, массив.</summary>
    public static readonly Construct ObjectsWithTag = new("Objects")
    {
        In = { ["Tag"] = "string" },
        Out = { ["Value"] = "array" },
        Fields =
        {
            ["Tag"] = Field.Text("Enemy"),
        },
        Expr = "PgArray.Tagged($Tag)",
        Items = "object",
    };
}
