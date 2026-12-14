namespace PG.LogicGraph.Constructs;

public static partial class Maps
{
    /// <summary>Есть ли ключ в словаре.</summary>
    public static readonly Construct MapHas = new("Maps")
    {
        In = { ["Key"] = "string" },
        Out = { ["Result"] = "bool" },
        Fields =
        {
            ["Name"] = Field.Choice("") with { Source = "variables:map" },
            ["Key"] = Field.Text(""),
        },
        Expr = "%Name.ContainsKey($Key)",
    };
}
