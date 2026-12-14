using PG.Core;

namespace PG;

/// <summary>Надпись (Text на том же объекте) берёт слова из таблицы переводов.</summary>
[AddComponentMenu("interface")]
public record struct LocalizeText : IComponent
{
    [Kind("text_key")]
    public string Key;

    internal static LocalizeText Read(ComponentReader c) => new() { Key = c.Text("Key", "") };
}

/// <summary>Картинка (Image) своя на каждом языке: рядом с «Logo.png» лежит «Logo.Russian.png».</summary>
[AddComponentMenu("interface")]
public record struct LocalizeImage : IComponent
{
    internal static LocalizeImage Read(ComponentReader c) => default;
}

/// <summary>Список (Dropdown) сам показывает языки игры и переключает их.</summary>
[AddComponentMenu("interface")]
public record struct LanguageList : IComponent
{
    internal static LanguageList Read(ComponentReader c) => default;
}

/// <summary>Объект есть только на этих языках: через запятую, как в заголовке таблицы.</summary>
[AddComponentMenu("interface")]
public record struct LanguageOnly : IComponent
{
    public string Languages;

    public readonly bool Fits(string language) => (Languages ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) is var all && (all.Length == 0 || all.Contains(language));

    internal static LanguageOnly Read(ComponentReader c) => new() { Languages = c.Text("Languages", "") };
}

public static class LanguageComponents
{
    public static void AddTo(GameCode code)
    {
        code.AddComponent(nameof(LocalizeText), LocalizeText.Read);
        code.AddComponent(nameof(LocalizeImage), LocalizeImage.Read);
        code.AddComponent(nameof(LanguageList), LanguageList.Read);
        code.AddComponent(nameof(LanguageOnly), LanguageOnly.Read);
        code.AddCall("Object", "SetLanguage", "str", static (_, a) => Localization.SetLanguage(a.Text));
    }
}
