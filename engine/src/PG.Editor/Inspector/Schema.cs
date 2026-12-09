using System.Text.Json;
using System.Text.RegularExpressions;

namespace PG.Editor.Inspector;

/// <summary>Поле компонента, как его описывает редактор (editor/pg_editor/data/components.json и компоненты из скриптов).</summary>
public sealed record SchemaField(string Name, string Kind, JsonElement Default, float Min, float Max, IReadOnlyList<string> Options, bool Slider,
    IReadOnlyDictionary<string, JsonElement[]> When, IReadOnlyDictionary<string, JsonElement[]> Unless, string Tip)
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

    public static IReadOnlyDictionary<string, IReadOnlyList<SchemaField>> Components => components;

    /// <summary>Описание поменялось: новые скрипты, другой проект.</summary>
    public static event Action? changed;

    internal static void Forget()
    {
        components = [];
        changed = null;                                 // окна прошлого процесса окон больше не слушают
    }

    internal static void Read(JsonElement all)
    {
        var next = new Dictionary<string, IReadOnlyList<SchemaField>>();
        foreach (var component in all.EnumerateObject())
            next[component.Name] = [.. component.Value.EnumerateArray().Select(Field)];
        components = next;
        changed?.Invoke();
    }

    private static SchemaField Field(JsonElement f)
    {
        float Number(string name, float usual) => f.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : usual;
        IReadOnlyDictionary<string, JsonElement[]> Rules(string name) => f.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object
            ? v.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.Array ? p.Value.EnumerateArray().Select(x => x.Clone()).ToArray() : [p.Value.Clone()])
            : new Dictionary<string, JsonElement[]>();
        return new SchemaField(f.GetProperty("name").GetString() ?? "", f.GetProperty("kind").GetString() ?? "", f.TryGetProperty("default", out var d) ? d.Clone() : default,
            Number("min", -1e6f), Number("max", 1e6f), f.TryGetProperty("options", out var o) && o.ValueKind == JsonValueKind.Array ? [.. o.EnumerateArray().Select(x => x.ToString())] : [],
            f.TryGetProperty("slider", out var s) && s.ValueKind == JsonValueKind.True, Rules("when"), Rules("unless"), f.TryGetProperty("tip", out var tip) ? tip.GetString() ?? "" : "");
    }

    /// <summary>WalkSpeed -> Walk Speed, как в Unity; anchor_x -> Anchor X (как schema.label в редакторе).</summary>
    public static string Label(string name) => name == name.ToLowerInvariant()
        ? string.Join(' ', name.Split('_').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w))
        : Words().Replace(name, " ");

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex Words();
}
