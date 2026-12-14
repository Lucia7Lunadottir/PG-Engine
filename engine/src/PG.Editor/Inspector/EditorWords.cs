namespace PG.Editor.Inspector;

/// <summary>
/// Надписи на языке редактора: те же ключи, что у старых окон (locales/*.json), переводит сам редактор.
/// Так у окон на C# нет второй копии переводов. <c>EditorWords.Load(keys); EditorWords.Of("terrain.size")</c>.
/// </summary>
public static class EditorWords
{
    private static readonly Dictionary<string, string> known = [];

    internal static void Forget() => known.Clear();

    /// <summary>Спросить редактор разом обо всех ключах, которых ещё нет.</summary>
    public static void Load(IEnumerable<string> keys)
    {
        var missing = keys.Where(k => !known.ContainsKey(k)).Distinct().ToArray();
        if (missing.Length == 0) return;
        if (ExtensionHost.Current is null) return;      // редактора нет (окно собрали в тесте): надписи остаются ключами
        try
        {
            foreach (var p in ExtensionHost.Current.Bridge.Call("translate", new() { ["keys"] = missing }).EnumerateObject())
                known[p.Name] = p.Value.GetString() ?? p.Name;
        }
        catch (EditorException)
        {
            foreach (var k in missing) known[k] = k;
        }
    }

    /// <summary>Перевод с несколькими значениями: «{0}», «{1}»… заменяются по порядку, как tr(key, a, b) в редакторе.</summary>
    public static string Format(string key, params object?[] values)
    {
        string text = Of(key);
        for (int i = 0; i < values.Length; i++) text = text.Replace("{" + i + "}", values[i]?.ToString() ?? "");
        return text;
    }

    /// <summary>Перевод; «{}» в нём заменяется на value, как tr(key, value) в редакторе.</summary>
    public static string Of(string key, object? value = null)
    {
        if (!known.ContainsKey(key)) Load([key]);
        var text = known.GetValueOrDefault(key, key);
        return value is null ? text : text.Replace("{}", value.ToString()).Replace("{0}", value.ToString());
    }
}
