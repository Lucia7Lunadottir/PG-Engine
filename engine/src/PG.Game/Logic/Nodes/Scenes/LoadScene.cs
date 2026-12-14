namespace PG.Logic;

public static partial class ScenesNodes
{
    /// <summary>Перейти на другую сцену: нынешняя уходит целиком. Scene — сцена проекта (ассет, файл .pgscene).</summary>
    [LogicNode("Scenes")]
    public static void LoadScene(SceneLink scene)
    {
        Scenes.Load(scene);
    }
}
