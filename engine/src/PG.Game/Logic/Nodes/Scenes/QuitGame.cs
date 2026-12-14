using System.Numerics;

namespace PG.Logic;

public static partial class ScenesNodes
{
    /// <summary>Выйти из игры.</summary>
    [LogicNode("Scenes")]
    public static void QuitGame()
    {
        Application.Quit();
    }
}
