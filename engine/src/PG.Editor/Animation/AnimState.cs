using System.Text.Json;
using PG.Editor.Inspector;

namespace PG.Editor.Animation;

/// <summary>
/// Поле значения под деревом: или подсказка (Note), или поле выбранной дорожки (Field) — то же, что в «Свойствах».
/// Owner, Component, Name — чьё это поле: нужно спискам (кости, клипы).
/// </summary>
public sealed record AnimValue(string Note, SchemaField? Field, string Owner, string Component, string Name, string Shape);

/// <summary>
/// Что показывает окно «Анимация» — ответ редактора на команду anim_state: какой клип открыт и можно ли его править,
/// его дорожки, дерево того, что можно двигать, ключи выбранной дорожки, время и значки кнопок.
/// </summary>
public sealed record AnimState(
    string Clip, string Item, bool Own, bool Convertible, double Length, bool Loop, bool Smooth, double Time, bool Playing,
    (string Kind, string Target)? Target, IReadOnlyList<LaneRow> Rows, IReadOnlyList<TargetGroup> Groups, IReadOnlyList<CurveKey> Keys,
    AnimValue Value, IReadOnlyDictionary<string, string> Icons)
{
    /// <summary>Пока редактор не ответил.</summary>
    public static readonly AnimState Empty = new("", "", false, false, 1, false, true, 0, false, null, [], [], [],
        new AnimValue("", null, "", "", "", ""), new Dictionary<string, string>());

    /// <summary>Имя выбранной дорожки одной строкой; пусто — ничего не выбрано.</summary>
    public string Track => Target is { } t ? $"{Clip}|{t.Kind}|{t.Target}" : "";

    public static AnimState Read(JsonElement a)
    {
        (string, string)? target = a.GetProperty("target") is { ValueKind: JsonValueKind.Array } t ? (Text(t[0]), Text(t[1])) : null;
        return new AnimState(
            Text(a.GetProperty("clip")), Text(a.GetProperty("item")), a.GetProperty("own").GetBoolean(), a.GetProperty("convertible").GetBoolean(),
            a.GetProperty("length").GetDouble(), a.GetProperty("loop").GetBoolean(), a.GetProperty("smooth").GetBoolean(),
            a.GetProperty("time").GetDouble(), a.GetProperty("playing").GetBoolean(), target,
            [.. a.GetProperty("rows").EnumerateArray().Select(ReadRow)], [.. a.GetProperty("groups").EnumerateArray().Select(ReadGroup)],
            [.. a.GetProperty("keys").EnumerateArray().Select(CurveKey.Read)], ReadValue(a.GetProperty("value")),
            a.GetProperty("icons").EnumerateObject().ToDictionary(i => i.Name, i => Text(i.Value)));
    }

    private static string Text(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static LaneRow ReadRow(JsonElement r) => new(Text(r.GetProperty("title")), [.. r.GetProperty("keys").EnumerateArray().Select(k => k.GetDouble())]);

    private static TargetGroup ReadGroup(JsonElement g) => new(Text(g.GetProperty("key")), Text(g.GetProperty("title")), g.GetProperty("open").GetBoolean(),
        [.. g.GetProperty("items").EnumerateArray().Select(ReadItem)]);

    private static TargetItem ReadItem(JsonElement i) => new(Text(i.GetProperty("kind")), Text(i.GetProperty("target")), Text(i.GetProperty("title")), Text(i.GetProperty("tip")),
        [.. i.GetProperty("parts").EnumerateArray().Select(p => (Text(p.GetProperty("kind")), Text(p.GetProperty("title"))))]);

    private static AnimValue ReadValue(JsonElement v)
    {
        if (v.TryGetProperty("note", out var note)) return new AnimValue(Text(note), null, "", "", "", "note|" + Text(note));
        var field = v.GetProperty("field");
        string owner = Text(v.GetProperty("owner"));
        string shape = $"{owner}|{field.GetRawText()}";
        return new AnimValue("", Schema.Parse(field), owner, Text(v.GetProperty("component")), Text(v.GetProperty("name")), shape);
    }
}
