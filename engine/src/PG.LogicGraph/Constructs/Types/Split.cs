namespace PG.LogicGraph.Constructs;

public static partial class Types
{
    /// <summary>Разобрать свою структуру на поля; у данных — прочитать поля файла .pgdata.</summary>
    public static readonly Construct Split = new("Types")
    {
        In = { ["Value"] = "any" },
        Fields =
        {
            ["Type"] = Field.Choice("") with { Source = "splittable", Tip = "своя структура или данные (.pgdata): выход на каждое поле" },
        },
    };
}
