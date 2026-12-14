namespace PG.LogicGraph.Constructs;

public static partial class Scenes
{
    /// <summary>Есть ли сохранение.</summary>
    public static readonly Construct HasSave = new("Scenes")
    {
        Out = { ["Result"] = "bool" },
        Fields =
        {
            ["Slot"] = Field.Text("save") with { Tip = "есть ли сохранение — для кнопки «Продолжить»" },
        },
        Expr = "SaveGame.Has($Slot)",
    };
}
