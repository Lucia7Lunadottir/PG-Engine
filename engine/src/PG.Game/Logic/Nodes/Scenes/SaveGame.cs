using System.Numerics;

namespace PG.Logic;

public static partial class ScenesNodes
{
    /// <summary>Сохранить игру: места объектов, их поля, ходы.</summary>
    [LogicNode("Scenes")]
    public static void SaveGame(string slot = "save")
    {
        global::PG.SaveGame.Save(slot);         // класс движка: имя узла совпадает с ним
    }
}
