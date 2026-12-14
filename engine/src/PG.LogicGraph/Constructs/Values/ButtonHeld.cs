namespace PG.LogicGraph.Constructs;

public static partial class Values
{
    /// <summary>Кнопка держится.</summary>
    public static readonly Construct ButtonHeld = new("Values")
    {
        Out = { ["Value"] = "bool" },
        Fields =
        {
            ["Action"] = Field.Text("Jump"),
        },
        Expr = "input.%Action.Held",
        Input = true,
    };
}
