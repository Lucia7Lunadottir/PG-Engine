using System.Numerics;

namespace PG.Logic;

public static partial class ScenesNodes
{
    /// <summary>Какая сцена сейчас.</summary>
    [LogicNode("Scenes", Out = "Value")]
    public static string CurrentScene() => (Scenes.Loaded.Count > 0 ? Scenes.Loaded[0] : "");
}
