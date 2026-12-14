namespace PG;

/// <summary>
/// Контроллер аниматора — файл .pgcontroller (или .controller из Unity), как AnimatorController. Поле в скрипте: <c>public AnimatorControllerLink Moves;</c>.
/// </summary>
[AssetFiles("pgcontroller", "controller")]
public readonly struct AnimatorControllerLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
