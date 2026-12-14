namespace PG.LogicGraph.Constructs;

public static partial class Interfaces
{
    /// <summary>Реализует ли объект интерфейс.</summary>
    public static readonly Construct DoesImplementInterface = new("Interfaces")
    {
        In = { ["Target"] = "object" },
        Out = { ["Result"] = "bool" },
        Fields =
        {
            ["Interface"] = Field.Choice("IInteractable") with { Source = "interfaces", Tip = "интерфейс проекта (.pginterface)" },
        },
        Expr = "$Target.Implements(\"%Interface\")",
    };
}
