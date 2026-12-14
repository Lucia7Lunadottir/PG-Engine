namespace PG.LogicGraph.Constructs;

public static partial class Files
{
    /// <summary>Текст JSON — обратно в структуру, как JsonUtility.FromJson.</summary>
    public static readonly Construct FromJson = new("Files")
    {
        In = { ["Text"] = "string" },
        Out = { ["Value"] = "any" },
        Fields =
        {
            ["Type"] = Field.Choice("") with { Source = "structs", Tip = "какую структуру прочитать (свои типы)" },
        },
        Expr = "JsonUtility.FromJson<%Type>(($Text).ToString())",
    };
}
