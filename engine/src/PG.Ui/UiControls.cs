using System.Globalization;

namespace PG.Pages;

/// <summary>
/// Поля: ввод текста, галочка, ползунок, список. Список на геймпаде листается влево и вправо;
/// список с атрибутом dropdown (DropdownField) мышью раскрывается.
/// </summary>
internal static class UiControls
{
    private const string OptionsKey = "options";
    private const string LabelsKey = "labels";
    private const string LabelKeysKey = "label-keys";

    public static bool IsText(UiElement e) => e.Tag == "input" && !IsCheck(e) && !IsRange(e);

    /// <summary>Многострочное поле ввода: Enter — новая строка, текст переносится по ширине.</summary>
    public static bool IsMultiline(UiElement e) => e.Tag == "input" && e.Attributes.ContainsKey("multiline");

    public static bool IsCheck(UiElement e) => e.Tag == "input" && e.Get("type") == "checkbox";

    public static bool IsRange(UiElement e) => e.Tag == "input" && e.Get("type") == "range";

    public static bool IsList(UiElement e) => e.Tag == "select";

    /// <summary>Раскрывается по щелчку мыши.</summary>
    public static bool DropsDown(UiElement e) => IsList(e) && e.Attributes.ContainsKey("dropdown");

    public static string[] Options(UiElement e) => e.Get(OptionsKey).Length == 0 ? [] : e.Get(OptionsKey).Split('\n');

    /// <summary>Что показывать вместо значения (у клипа — имя, а не путь). Строк столько же, сколько значений.</summary>
    public static string[] Labels(UiElement e)
    {
        var values = Options(e);
        var labels = e.Get(LabelsKey).Split('\n');
        return labels.Length == values.Length ? labels : values;
    }

    /// <summary>Значки строк списка (файлы картинок), по одному на значение; пусто — список без значков.</summary>
    public static string[] Icons(UiElement e)
    {
        var icons = e.Get("icons").Split('\n');
        return icons.Length == Options(e).Length && e.Get("icons").Length > 0 ? icons : [];
    }

    /// <summary>Значок выбранного в списке (файл картинки); пусто — у списка значков нет или выбранного нет среди строк.</summary>
    public static string IconOf(UiElement e)
    {
        var icons = Icons(e);
        int at = Array.IndexOf(Options(e), e.Get("value"));
        return at >= 0 && at < icons.Length ? icons[at] : "";
    }

    private static string LabelOf(UiElement e)
    {
        var value = e.Get("value");
        int at = Array.IndexOf(Options(e), value);
        return at >= 0 ? Labels(e)[at] : value;
    }

    /// <summary>На нём можно остановиться с геймпада.</summary>
    public static bool CanFocus(UiElement e) => !e.Disabled && (e.Tag is "button" or "input" or "select" || e.Attributes.ContainsKey("onclick") || e.Attributes.ContainsKey("tabindex"));

    /// <summary>Что написано на элементе.</summary>
    /// <summary>У выделенных объектов значения разные: поле показывает «—», как showMixedValue.</summary>
    public static bool IsMixed(UiElement e) => e.Attributes.ContainsKey("mixed");

    public static string Words(UiElement e)
    {
        if (IsMixed(e) && (IsText(e) || IsList(e))) return "—";
        if (IsText(e))
        {
            var value = e.Get("value");
            return value.Length == 0 ? e.Get("placeholder") : e.Get("type") == "password" ? new string('•', value.Length) : value;
        }
        if (DropsDown(e)) return LabelOf(e) is { Length: > 0 } label ? label : "—";
        if (IsList(e)) return $"‹  {LabelOf(e)}  ›";
        if (e.Tag == "input") return "";
        return e.Style.Upper ? e.Text.ToUpper(CultureInfo.CurrentCulture) : e.Text;
    }

    /// <summary>
    /// Строка списка из &lt;option&gt;. Как в HTML: value — что получит onchange, текст — что видно
    /// (&lt;option value="2"&gt;Среднее&lt;/option&gt;); нет value — то и другое текст. data-key — перевод видимого.
    /// </summary>
    public static void AddOption(UiElement list, string text, UiElement option)
    {
        var value = option.Get("value") is { Length: > 0 } given ? given : text;
        if (list.Tag != "select" || value.Length == 0) return;
        bool first = list.Get(OptionsKey).Length == 0;
        list.Set(OptionsKey, Joined(list, OptionsKey, value, first));
        list.Set(LabelsKey, Joined(list, LabelsKey, text.Length > 0 ? text : value, first));
        list.Set(LabelKeysKey, Joined(list, LabelKeysKey, option.Get("data-key"), first));
        if (list.Get("value").Length == 0 || option.Attributes.ContainsKey("selected"))
            list.Set("value", value);
    }

    private static string Joined(UiElement list, string key, string added, bool first) => first ? added : list.Get(key) + "\n" + added;

    /// <summary>Перевести видимые строки списка по data-key его &lt;option&gt;: translate(ключ, как было).</summary>
    public static void TranslateOptions(UiElement list, Func<string, string, string> translate)
    {
        var keys = list.Get(LabelKeysKey).Split('\n');
        var labels = Labels(list);
        if (keys.Length != labels.Length || keys.All(key => key.Length == 0)) return;
        list.Set(LabelsKey, string.Join("\n", labels.Select((label, index) => keys[index].Length > 0 ? translate(keys[index], label) : label)));
    }

    private static float Number(UiElement e, string name, float usual) =>
        float.TryParse(e.Get(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : usual;

    /// <summary>Ползунок: какая доля пройдена.</summary>
    public static float Part(UiElement e)
    {
        float low = Number(e, "min", 0), high = Number(e, "max", 100);
        return high <= low ? 0 : Math.Clamp((Number(e, "value", low) - low) / (high - low), 0, 1);
    }

    /// <summary>true — значение стало другим.</summary>
    public static bool SetPart(UiElement e, float part)
    {
        float low = Number(e, "min", 0), high = Number(e, "max", 100), step = Number(e, "step", (high - low) / 100);
        float value = low + Math.Clamp(part, 0, 1) * (high - low);
        if (step > 0) value = low + MathF.Round((value - low) / step) * step;
        return SetValue(e, Math.Clamp(value, low, high).ToString("0.####", CultureInfo.InvariantCulture));
    }

    public static bool SetValue(UiElement e, string value)
    {
        if (e.Get("value") == value) return false;
        e.Set("value", value);
        return true;
    }

    /// <summary>Влево или вправо с геймпада. false — этому полю всё равно.</summary>
    public static bool Turn(UiElement e, int way, out bool changed)
    {
        changed = false;
        if (IsRange(e))
        {
            float low = Number(e, "min", 0), high = Number(e, "max", 100), step = Math.Max(Number(e, "step", 0), (high - low) / 20);
            changed = SetPart(e, Part(e) + way * step / Math.Max(1e-5f, high - low));
            return true;
        }
        if (!IsList(e)) return false;
        var all = e.Get(OptionsKey).Split('\n');
        int now = Math.Max(0, Array.IndexOf(all, e.Get("value")));
        changed = SetValue(e, all[(now + way + all.Length) % all.Length]);
        return true;
    }

    public static void Toggle(UiElement e)
    {
        if (e.Attributes.ContainsKey("checked")) e.Unset("checked");
        else e.Set("checked", "");
    }

    /// <summary>Многострочное поле: вверх и вниз — на ту же букву соседнего абзаца, Home и End — к краям своего.</summary>
    private static int InLines(string value, int at, string key)
    {
        int start = at == 0 ? 0 : value.LastIndexOf('\n', at - 1) + 1;
        int end = value.IndexOf('\n', at) is >= 0 and var found ? found : value.Length;
        int column = at - start;
        switch (key)
        {
            case "Home":
                return start;
            case "End":
                return end;
            case "Up" when start > 0:
                int above = start < 2 ? 0 : value.LastIndexOf('\n', start - 2) + 1;
                return Math.Min(above + column, start - 1);
            case "Down" when end < value.Length:
                int below = value.IndexOf('\n', end + 1) is >= 0 and var next ? next : value.Length;
                return Math.Min(end + 1 + column, below);
            default:
                return at;
        }
    }

    /// <summary>Enter в многострочном поле: новая строка на месте курсора.</summary>
    public static bool NewLine(UiElement e)
    {
        var (value, at) = (e.Get("value"), Math.Clamp(e.Caret, 0, e.Get("value").Length));
        e.Caret = at + 1;
        return SetValue(e, value.Insert(at, "\n"));
    }

    // --- печать -------------------------------------------------------------------------------------
    public static bool Type(UiElement e, string text)
    {
        var (value, at) = (e.Get("value"), Math.Clamp(e.Caret, 0, e.Get("value").Length));
        var good = new string([.. text.Where(c => !char.IsControl(c))]);
        int most = (int)Number(e, "maxlength", 10000);
        good = good[..Math.Clamp(most - value.Length, 0, good.Length)];
        if (good.Length == 0) return false;
        e.Caret = at + good.Length;
        return SetValue(e, value.Insert(at, good));
    }

    /// <summary>Клавиша без буквы. true — текст изменился.</summary>
    public static bool Press(UiElement e, string key)
    {
        var (value, at) = (e.Get("value"), Math.Clamp(e.Caret, 0, e.Get("value").Length));
        if (IsMultiline(e) && key is "Up" or "Down" or "Home" or "End") e.Caret = InLines(value, at, key);
        else e.Caret = key switch { "Left" => Math.Max(0, at - 1), "Right" => Math.Min(value.Length, at + 1), "Home" => 0, "End" => value.Length, "Backspace" => Math.Max(0, at - 1), _ => at };
        e.Touch();
        return key switch
        {
            "Backspace" when at > 0 => SetValue(e, value.Remove(at - 1, 1)),
            "Delete" when at < value.Length => SetValue(e, value.Remove(at, 1)),
            _ => false,
        };
    }
}
