namespace PG.LogicGraph.Constructs;

public static partial class Components
{
    /// <summary>Убрать компонент.</summary>
    public static readonly Construct RemoveComponent = new("Components")
    {
        In = { ["Do"] = "flow", ["Target"] = "object" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Component"] = Field.Choice("Health") with { Source = "components", Tip = "компонент: встроенный, свой скрипт или другая логика" },
        },
        Code = "$Target.Remove<%Component>();",
    };
}
