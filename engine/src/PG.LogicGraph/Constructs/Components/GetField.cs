namespace PG.LogicGraph.Constructs;

public static partial class Components
{
    /// <summary>Поле компонента, GetComponent.</summary>
    public static readonly Construct GetField = new("Components")
    {
        In = { ["Target"] = "object" },
        Out = { ["Value"] = "any" },
        Fields =
        {
            ["Component"] = Field.Choice("Health") with { Source = "components", Tip = "компонент: встроенный, свой скрипт или другая логика" },
            ["Field"] = Field.Choice("Value") with { Source = "fields", Tip = "поле выбранного компонента" },
        },
        Expr = "$Target.Get<%Component>().%Field",
    };
}
