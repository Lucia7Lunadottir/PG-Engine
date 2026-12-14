namespace PG;

/// <summary>
/// Страница интерфейса — файл html, как VisualTreeAsset (UXML). Поле в скрипте: <c>public UiPageLink Menu;</c> — в «Свойствах» выбор страницы.
/// </summary>
[AssetFiles("html", "htm")]
public readonly struct UiPageLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
