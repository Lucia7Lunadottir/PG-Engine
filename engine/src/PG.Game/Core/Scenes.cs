namespace PG;

public enum LoadSceneMode
{
    /// <summary>Вместо нынешней сцены.</summary>
    Single,

    /// <summary>В придачу к ней.</summary>
    Additive,
}

/// <summary>Загрузка сцены, которая идёт, пока игра продолжается.</summary>
public sealed class SceneLoad
{
    /// <summary>От 0 до 1: для полоски загрузки.</summary>
    public float Progress { get; set; }

    /// <summary>Сцена уже в игре.</summary>
    public bool IsDone { get; set; }

    /// <summary>Такой сцены нет или файл испорчен.</summary>
    public bool Failed { get; set; }

    /// <summary>Выключи, если сцену надо подготовить заранее, а показать позже: тогда Progress дойдёт до 0.9 и подождёт.</summary>
    public bool AllowSceneActivation { get; set; } = true;
}

/// <summary>Переход между сценами: <c>Scenes.Load(Next);</c>, где <c>public SceneLink Next;</c> — поле скрипта с выбранной сценой.</summary>
public static class Scenes
{
    /// <summary>Загрузить в конце кадра. Игра на это время остановится.</summary>
    public static void Load(SceneLink scene, LoadSceneMode mode = LoadSceneMode.Single) => Ask(new SceneOrder(scene.Name, mode, SceneAction.Load, null));

    /// <summary>Загрузить, не останавливая игру.</summary>
    public static SceneLoad LoadAsync(SceneLink scene, LoadSceneMode mode = LoadSceneMode.Single)
    {
        var load = new SceneLoad();
        Ask(new SceneOrder(scene.Name, mode, SceneAction.LoadAsync, load));
        return load;
    }

    /// <summary>Убрать сцену, добавленную через Additive.</summary>
    public static void Unload(SceneLink scene) => Ask(new SceneOrder(scene.Name, LoadSceneMode.Additive, SceneAction.Unload, null));

    /// <summary>Загрузить нынешнюю сцену заново: «начать сначала».</summary>
    public static void Restart()
    {
        if (World.Current is { LoadedScenes: [var first, ..] }) Load(new SceneLink(first));
    }

    /// <summary>Какие сцены сейчас в игре. Первая — главная.</summary>
    public static IReadOnlyList<string> Loaded => World.Current?.LoadedScenes ?? [];

    private static void Ask(SceneOrder order) => World.Current?.AskScene(order);
}

public enum SceneAction { Load, LoadAsync, Unload }

/// <summary>Просьба игры о сцене.</summary>
public readonly record struct SceneOrder(string Name, LoadSceneMode Mode, SceneAction Action, SceneLoad? Load);
