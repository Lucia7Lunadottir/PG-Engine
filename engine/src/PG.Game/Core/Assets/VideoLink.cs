namespace PG;

/// <summary>
/// Ролик — файл mp4, webm, mkv, mov, ogv. Поле в скрипте: <c>public VideoLink Intro;</c> — в «Свойствах» выбор файла;
/// показать на весь экран: <c>Video.Play(Intro);</c>.
/// </summary>
[AssetFiles("mp4", "webm", "mkv", "mov", "ogv")]
public readonly struct VideoLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
