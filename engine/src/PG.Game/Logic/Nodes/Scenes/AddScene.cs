namespace PG.Logic;

public static partial class ScenesNodes
{
    /// <summary>Добавить сцену к нынешней (Additive): обе в игре сразу. Scene — сцена проекта (ассет, файл .pgscene).</summary>
    [LogicNode("Scenes")]
    public static void AddScene(SceneLink scene)
    {
        Scenes.Load(scene, LoadSceneMode.Additive);
    }
}
