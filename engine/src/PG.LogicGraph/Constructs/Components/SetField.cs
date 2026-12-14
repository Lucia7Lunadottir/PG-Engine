namespace PG.LogicGraph.Constructs;

public static partial class Components
{
    /// <summary>Записать поле компонента.</summary>
    public static readonly Construct SetField = new("Components")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Component"] = Field.Choice("Health") with { Source = "components", Tip = "компонент: встроенный, свой скрипт или другая логика" },
            ["Field"] = Field.Choice("Value") with { Source = "fields", Tip = "поле выбранного компонента" },
            ["Value"] = Field.Float(0),
        },
        Code = "{ var part = $Target.Get<%Component>(); part.%Field = $Value; $Target.Set(part); }",
    };
}
