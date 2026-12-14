namespace PG;

/// <summary>
/// Ассет Timeline — файл .pgtimeline, как TimelineAsset. Поле в скрипте: <c>public TimelineLink Intro;</c> —
/// в «Свойствах» выбор файла; сыграть: <c>self.Director.Play(Intro);</c>.
/// </summary>
public readonly struct TimelineLink(string path)
{
    /// <summary>Файл выбран.</summary>
    public bool Exists => path is { Length: > 0 };

    /// <summary>Путь к файлу в проекте (для движка).</summary>
    internal string Path => path ?? "";

    public override string ToString() => Path;
}
