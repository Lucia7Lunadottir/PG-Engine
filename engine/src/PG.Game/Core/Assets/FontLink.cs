namespace PG;

/// <summary>
/// Шрифт — файл ttf или otf, как Font. Поле в скрипте: <c>public FontLink Title;</c> — в «Свойствах» выбор шрифта.
/// </summary>
[AssetFiles("ttf", "otf")]
public readonly struct FontLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
