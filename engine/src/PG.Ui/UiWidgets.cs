using System.Globalization;
using System.Runtime.CompilerServices;

namespace PG.Pages;

/// <summary>
/// Дерево элементов для настоящих виджетов редактора (Qt): вместо картинки — что за элемент, его текст, значение и дети.
/// У каждого элемента свой ключ на всю его жизнь: по нему редактор обновляет уже созданный виджет, а не строит заново.
/// </summary>
public static class UiWidgets
{
    private static readonly ConditionalWeakTable<UiElement, string> Keys = [];
    private static long next;

    // атрибуты, которые нужны виджету: остальное — для раскладки страницы, редактору не нужно
    private static readonly string[] Wanted = ["type", "value", "checked", "mixed", "options", "labels", "min", "max", "step", "placeholder", "disabled", "dropdown", "src", "title", "accept"];

    public static string KeyOf(UiElement e) => Keys.GetValue(e, static _ => Interlocked.Increment(ref next).ToString(CultureInfo.InvariantCulture));

    /// <summary>k — ключ, t — тег, x — текст, c — классы, a — атрибуты, h — спрятан, r — дети в строку, n — дети.</summary>
    public static Dictionary<string, object> Tree(UiElement e)
    {
        var node = new Dictionary<string, object> { ["k"] = KeyOf(e), ["t"] = e.Tag };
        if (e.Text.Length > 0) node["x"] = e.Text;
        if (e.Classes.Count > 0) node["c"] = e.Classes.ToArray();
        var attributes = Wanted.Where(e.Attributes.ContainsKey).ToDictionary(a => a, a => e.Attributes[a]);
        if (attributes.Count > 0) node["a"] = attributes;
        if (e.Own.TryGetValue("display", out var display) && display == "none") node["h"] = true;
        if (e.Own.TryGetValue("flex-direction", out var way) && way.StartsWith("row", StringComparison.Ordinal))
            node["r"] = true;
        if (e.Children.Count > 0) node["n"] = e.Children.Select(Tree).ToArray();
        return node;
    }

    public static UiElement? Find(UiElement root, string key) => root.Everyone().FirstOrDefault(e => Keys.TryGetValue(e, out var k) && k == key);
}
