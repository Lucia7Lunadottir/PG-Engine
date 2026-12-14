namespace PG.LogicGraph.Constructs;

public static partial class Scenes
{
    /// <summary>Загрузить сохранённую игру.</summary>
    public static readonly Construct LoadGame = new("Scenes")
    {
        In = { ["Do"] = "flow" },
        Out = { ["Then"] = "flow" },
        Fields =
        {
            ["Slot"] = Field.Text("save"),
        },
        Code = "SaveGame.Load($Slot); transform = self.Get<Transform>();",
    };
}
