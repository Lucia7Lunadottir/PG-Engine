namespace PG.LogicGraph.Constructs;

public static partial class Components
{
    /// <summary>Есть ли компонент, GetComponent.</summary>
    public static readonly Construct HasComponent = new("Components")
    {
        In = { ["Target"] = "object" },
        Out = { ["Result"] = "bool" },
        Fields =
        {
            ["Component"] = Field.Choice("Health") with { Source = "components", Tip = "компонент: встроенный, свой скрипт или другая логика" },
        },
        Expr = "$Target.Has<%Component>()",
    };
}
