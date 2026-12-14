using System.Numerics;

namespace PG.Logic;

public static partial class ScenesNodes
{
    /// <summary>Начать сцену заново.</summary>
    [LogicNode("Scenes")]
    public static void RestartScene()
    {
        Scenes.Restart();
    }
}
