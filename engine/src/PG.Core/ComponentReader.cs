using System;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace PG.Core;

/// <summary>Безопасное чтение полей компонента: испорченное значение заменяется запасным.</summary>
public readonly struct ComponentReader(JsonElement json)
{
    private bool Find(string name, JsonValueKind kind, out JsonElement value)
    {
        value = default;
        return json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out value) && value.ValueKind == kind;
    }

    /// <summary>Вся запись компонента как есть.</summary>
    public JsonElement Values => json;

    /// <summary>Как есть: для списков и вложенных записей.</summary>
    public JsonElement Json(string name) => json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) ? value : default;

    public float Float(string name, float fallback) =>
        Find(name, JsonValueKind.Number, out var v) ? v.GetSingle() : fallback;

    public bool Bool(string name, bool fallback) =>
        Find(name, JsonValueKind.True, out _) || (!Find(name, JsonValueKind.False, out _) && fallback);

    public string Text(string name, string fallback) =>
        Find(name, JsonValueKind.String, out var v) ? v.GetString()! : fallback;

    public Vector3 Vector(string name, Vector3 fallback)
    {
        if (!Find(name, JsonValueKind.Array, out var v) || v.GetArrayLength() != 3) return fallback;
        foreach (var n in v.EnumerateArray())
            if (n.ValueKind != JsonValueKind.Number) return fallback;
        return new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());
    }

    public Vector2 Vector2(string name, Vector2 fallback)
    {
        if (!Find(name, JsonValueKind.Array, out var v) || v.GetArrayLength() != 2 || v[0].ValueKind != JsonValueKind.Number || v[1].ValueKind != JsonValueKind.Number)
            return fallback;
        return new Vector2(v[0].GetSingle(), v[1].GetSingle());
    }

    /// <summary>
    /// Массив: в «Свойствах» это список, у строки одно поле Value — [{"Value": 1}, {"Value": 2}]. read читает Value
    /// одной строки. Нет списка — пустой массив.
    /// </summary>
    public T[] List<T>(string name, Func<ComponentReader, T> read)
    {
        if (!Find(name, JsonValueKind.Array, out var rows)) return [];
        var result = new T[rows.GetArrayLength()];
        int n = 0;
        foreach (var row in rows.EnumerateArray()) result[n++] = read(new ComponentReader(row));
        return result;
    }

    public T Enum<T>(string name, T fallback) where T : struct, System.Enum => System.Enum.TryParse<T>(Text(name, ""), out var v) ? v : fallback;

    /// <summary>Цвет "#rrggbb", каналы от 0 до 1.</summary>
    public Vector3 Color(string name, Vector3 fallback)
    {
        var text = Text(name, "");
        return text.Length == 7 && text[0] == '#'
               && int.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)
            ? new Vector3(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255) / 255f
            : fallback;
    }
}
