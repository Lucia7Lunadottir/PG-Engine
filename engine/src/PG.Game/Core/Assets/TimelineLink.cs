namespace PG;

/// <summary>
/// Ассет Timeline — файл .pgtimeline. Поле в скрипте: <c>public TimelineLink Intro;</c> —
/// в «Свойствах» выбор файла; сыграть: <c>self.Director.Play(Intro);</c>.
/// </summary>
[AssetFiles("pgtimeline")]
public readonly struct TimelineLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
