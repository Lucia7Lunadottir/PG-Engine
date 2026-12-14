namespace PG;

/// <summary>
/// Сцена — файл .pgscene. Поле в скрипте: <c>public SceneLink Next;</c> — в «Свойствах» выбор сцены;
/// перейти: <c>Scenes.Load(Next);</c>.
/// </summary>
[AssetFiles("pgscene")]
public readonly struct SceneLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    /// <summary>Имя сцены — название файла без .pgscene: так её зовут Scenes.Loaded и сборка игры.</summary>
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public override string ToString() => Path;
}
