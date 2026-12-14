namespace PG;

/// <summary>
/// Картинка — файл png, jpg, bmp, tga, как Texture2D. Поле в скрипте: <c>public TextureLink Icon;</c> — в «Свойствах» выбор картинки.
/// </summary>
[AssetFiles("png", "jpg", "jpeg", "bmp", "tga")]
[ImportSettings(typeof(TextureImport))]
public readonly struct TextureLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
