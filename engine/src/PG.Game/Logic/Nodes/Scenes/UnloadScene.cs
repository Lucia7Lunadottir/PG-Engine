namespace PG.Logic;

public static partial class ScenesNodes
{
    /// <summary>Убрать сцену, добавленную через AddScene. Scene — сцена проекта (ассет, файл .pgscene).</summary>
    [LogicNode("Scenes")]
    public static void UnloadScene(SceneLink scene)
    {
        Scenes.Unload(scene);
    }
}
