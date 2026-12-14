namespace PG.LogicGraph.Constructs;

public static partial class Components
{
    /// <summary>Вызвать метод компонента со значением.</summary>
    public static readonly Construct CallComponentWith = new("Components")
    {
        In = { ["Do"] = "flow", ["Target"] = "object", ["Value"] = "any" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Component"] = Field.Choice("") with { Source = "callable", Tip = "компонент проекта с открытыми методами (public void …)" },
            ["Method"] = Field.Choice("") with { Source = "component_methods:value", Tip = "метод с одним значением: public void Hurt(float amount)" },
            ["Value"] = Field.Float(0),
        },
        Code = "{ var part = $Target.Get<%Component>(); part.%Method($Value); $Target.Set(part); }",
    };
}
