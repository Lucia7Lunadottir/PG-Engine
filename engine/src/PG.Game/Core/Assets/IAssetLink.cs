namespace PG;

/// <summary>
/// Ссылка на ассет — файл проекта (её правило 14.12: ассеты — ссылками, не текстом), как ссылки на ассеты в Unity.
/// Все ссылки одного вида: в скрипте это поле, в «Свойствах» — выбор файла, в «Логике» — поле узла и тип переменной.
/// <para>
/// Новый вид ассета — readonly struct рядом: <c>[AssetFiles("pgtimeline")] public readonly struct TimelineLink(string path) : IAssetLink</c>.
/// Больше ничего писать не нужно: «Свойства», чтение из сцены, генератор и «Логика» узнают его сами.
/// </para>
/// </summary>
public interface IAssetLink
{
    /// <summary>Путь к файлу в проекте; пусто — файл не выбран.</summary>
    string Path { get; }

    /// <summary>Файл выбран.</summary>
    bool Exists { get; }
}

/// <summary>Какие файлы подходят этой ссылке: расширения без точки.</summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class AssetFilesAttribute(params string[] extensions) : Attribute
{
    public string[] Extensions => extensions;
}

/// <summary>
/// Настройки файлов этого вида в «Свойствах» (как Import Settings в Unity): struct с полями и атрибутами,
/// <c>[ImportSettings(typeof(TextureImport))]</c>. Хранятся в паспорте файла .meta («import»).
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class ImportSettingsAttribute(Type fields) : Attribute
{
    public Type Fields => fields;
}
