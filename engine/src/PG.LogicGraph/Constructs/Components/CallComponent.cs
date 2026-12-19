namespace PG.LogicGraph.Constructs;

public static partial class Components
{
    /// <summary>Вызвать метод компонента.</summary>
    public static readonly Construct CallComponent = new("Components")
    {
        In = { ["Do"] = "flow", ["Target"] = "object" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Component"] = Field.Choice("") with { Source = "callable", Tip = "компонент проекта с открытыми методами (public void …)" },
            ["Method"] = Field.Choice("") with { Source = "component_methods:none", Tip = "метод без значения: public void Open()" },
        },
        Code = "$Target.CallComponent(\"%Component\", \"%Method\");",       // как событие: метод с ObjectLink self получает объект
    };
}
