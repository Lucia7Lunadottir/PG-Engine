namespace PG.LogicGraph.Constructs;

public static partial class Objects
{
    /// <summary>Объекты с именем, массив.</summary>
    public static readonly Construct ObjectsNamed = new("Objects")
    {
        In = { ["Name"] = "string" },
        Out = { ["Value"] = "array" },
        Fields =
        {
            ["Name"] = Field.Text("Door"),
        },
        Expr = "PgArray.Named($Name)",
        Items = "object",
    };
}
