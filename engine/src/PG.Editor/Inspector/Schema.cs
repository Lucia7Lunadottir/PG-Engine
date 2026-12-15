using System.Text.Json;
using System.Text.RegularExpressions;

namespace PG.Editor.Inspector;

/// <summary>Поле компонента, как его описывает редактор (editor/pg_editor/data/components.json и компоненты из скриптов).</summary>
public sealed record SchemaField(string Name, string Kind, JsonElement Default, float Min, float Max, IReadOnlyList<string> Options, bool Slider,
    IReadOnlyDictionary<string, JsonElement[]> When, IReadOnlyDictionary<string, JsonElement[]> Unless, string Tip, IReadOnlyList<SchemaField>? Item = null, string Do = "", string Ramp = "")
{
    /// <summary>Нужно ли сейчас поле: угол конуса есть только у прожектора (как schema.visible в редакторе).</summary>
    public bool Visible(Func<string, JsonElement?> value)
    {
        foreach (var (name, banned) in Unless)
            if (value(name) is { } v && banned.Any(b => Same(b, v))) return false;
        foreach (var (name, allowed) in When)
            if (value(name) is not { } v || !allowed.Any(a => Same(a, v))) return false;
        return true;
    }

    private static bool Same(JsonElement a, JsonElement b) => a.GetRawText() == b.GetRawText()
        || a.ValueKind is JsonValueKind.True or JsonValueKind.False && b.ValueKind == a.ValueKind;
}

/// <summary>Какие бывают компоненты. Присылает редактор (сообщение "schema"), второй копии описания нет.</summary>
public static partial class Schema
{
    private static Dictionary<string, IReadOnlyList<SchemaField>> components = [];
    private static Dictionary<string, (string Key, string Title)> groups = [];
    private static Dictionary<string, Dictionary<string, string>> calls = [];
    private static Dictionary<string, string[]> assets = [];
    private static Dictionary<string, List<(string Title, JsonElement Values)>> presets = [];

    /// <summary>
    /// Готовые наборы значений компонента ([ComponentPreset] в PG.Game/Components/Presets): название кнопки и поля, которые она
    /// ставит разом. У неба — «День», «Закат», «Ночь»; у частиц — «Огонь», «Дым». Нет наборов — пусто.
    /// </summary>
    public static IReadOnlyList<(string Title, JsonElement Values)> PresetsOf(string component) =>
        presets.TryGetValue(component, out var found) ? found : [];

    /// <summary>Какие файлы подходят ассету: asset:Scene → pgscene (её правило 14.12: ассеты — ссылками, не текстом).</summary>
    public static string[] FilesOf(string assetKind) => assets.GetValueOrDefault(assetKind, []);

    /// <summary>
    /// Что событие может вызвать у объекта: «Door.Open» → что нужно методу ("" — ничего, "float", "str"…).
    /// Object — у любого объекта, остальное — по его компонентам.
    /// </summary>
    public static IReadOnlyDictionary<string, string> CallsOf(IEnumerable<string> owned) =>
        owned.Prepend("Object").Where(calls.ContainsKey).SelectMany(c => calls[c].Select(m => (Key: $"{c}.{m.Key}", m.Value)))
            .GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Value);

    /// <summary>Всё, что вообще можно вызвать: методы всех компонентов (у страницы HTML хозяин заранее не известен).</summary>
    public static IReadOnlyDictionary<string, string> AllCalls() => CallsOf(calls.Keys.Where(c => c != "Object"));

    /// <summary>Группа компонента для «Добавить компонент»: ключ и название на языке редактора.</summary>
    public static (string Key, string Title) GroupOf(string component) => groups.GetValueOrDefault(component, ("other", "Other"));

    public static IReadOnlyDictionary<string, IReadOnlyList<SchemaField>> Components => components;

    /// <summary>Описание поменялось: новые скрипты, другой проект.</summary>
    public static event Action? changed;

    internal static void Forget()
    {
        components = [];
        groups = [];
        calls = [];
        assets = [];
        presets = [];
        changed = null;                                 // окна прошлого процесса окон больше не слушают
    }

    internal static void Read(JsonElement all, JsonElement? grouped = null, JsonElement? methods = null, JsonElement? kinds = null, JsonElement? ready = null)
    {
        if (ready is { ValueKind: JsonValueKind.Object } r)
            presets = r.EnumerateObject().ToDictionary(c => c.Name, c => c.Value.EnumerateArray().Select(p => (p[0].GetString() ?? "", p[1].Clone())).ToList());
        if (kinds is { ValueKind: JsonValueKind.Object } k)
            assets = k.EnumerateObject().ToDictionary(a => a.Name, a => a.Value.EnumerateArray().Select(x => x.GetString() ?? "").ToArray());
        if (methods is { ValueKind: JsonValueKind.Object } m)
            calls = m.EnumerateObject().ToDictionary(c => c.Name, c => c.Value.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? ""));
        if (grouped is { ValueKind: JsonValueKind.Object } g)
            groups = g.EnumerateObject().ToDictionary(p => p.Name, p => (p.Value[0].GetString() ?? "other", p.Value[1].GetString() ?? ""));
        var next = new Dictionary<string, IReadOnlyList<SchemaField>>();
        foreach (var component in all.EnumerateObject())
            next[component.Name] = [.. component.Value.EnumerateArray().Select(Field)];
        components = next;
        changed?.Invoke();
    }

    /// <summary>Описание одного поля, как его присылает редактор (поля материала приходят отдельно от компонентов).</summary>
    internal static SchemaField Parse(JsonElement f) => Field(f);

    private static SchemaField Field(JsonElement f)
    {
        float Number(string name, float usual) => f.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : usual;
        IReadOnlyDictionary<string, JsonElement[]> Rules(string name) => f.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object
            ? v.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.Array ? p.Value.EnumerateArray().Select(x => x.Clone()).ToArray() : [p.Value.Clone()])
            : new Dictionary<string, JsonElement[]>();
        return new SchemaField(f.GetProperty("name").GetString() ?? "", f.GetProperty("kind").GetString() ?? "", f.TryGetProperty("default", out var d) ? d.Clone() : default,
            Number("min", -1e6f), Number("max", 1e6f), f.TryGetProperty("options", out var o) && o.ValueKind == JsonValueKind.Array ? [.. o.EnumerateArray().Select(x => x.ToString())] : [],
            f.TryGetProperty("slider", out var s) && s.ValueKind == JsonValueKind.True, Rules("when"), Rules("unless"), f.TryGetProperty("tip", out var tip) ? tip.GetString() ?? "" : "",
            f.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.Array ? [.. item.EnumerateArray().Select(Field)] : null,
            f.TryGetProperty("do", out var act) && act.ValueKind == JsonValueKind.String ? act.GetString() ?? "" : "",
            f.TryGetProperty("ramp", out var ramp) && ramp.ValueKind == JsonValueKind.String ? ramp.GetString() ?? "" : "");
    }

    /// <summary>WalkSpeed -> Walk Speed; anchor_x -> Anchor X (как schema.label в редакторе).</summary>
    public static string Label(string name) => name == name.ToLowerInvariant()
        ? string.Join(' ', name.Split('_').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w))
        : Words().Replace(char.ToUpperInvariant(name[0]) + name[1..], " ");      // blendIn → Blend In

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex Words();
}
