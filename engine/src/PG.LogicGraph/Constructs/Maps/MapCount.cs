namespace PG.LogicGraph.Constructs;

public static partial class Maps
{
    /// <summary>Сколько ключей в словаре.</summary>
    public static readonly Construct MapCount = new("Maps")
    {
        Out = { ["Result"] = "float" },
        Fields =
        {
            ["Name"] = Field.Choice("") with { Source = "variables:map" },
        },
        Expr = "(float)%Name.Count",
    };
}
