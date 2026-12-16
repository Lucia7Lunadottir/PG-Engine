using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>Правка нескольких выделенных сразу — одно правило для всех «Свойств» (перенос с editor core/several.py).</summary>
public static class Several
{
    /// <summary>Значение внутри записи по пути ключей; нет — null.</summary>
    public static JsonNode? At(JsonNode? record, IEnumerable<string> path)
    {
        foreach (var key in path) record = record is JsonObject o ? o[key] : null;
        return record;
    }

    /// <summary>Несколько чисел (место, поворот), а не список событий.</summary>
    public static bool IsVector(JsonNode? value) =>
        value is JsonArray a && a.Count > 0 && a.All(n => n is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number);

    /// <summary>
    /// Изменили X у одного — у остальных тоже меняется только X, а Y и Z остаются своими. forced — ось, которую ввели в
    /// поле «—»: она меняется у всех, даже если число совпало с показанным.
    /// </summary>
    public static JsonArray OnlyChanged(JsonArray old, JsonArray fresh, JsonArray own, int? forced = null)
    {
        var result = new JsonArray();
        for (int k = 0; k < Math.Min(old.Count, Math.Min(fresh.Count, own.Count)); k++)
            result.Add(!JsonNode.DeepEquals(fresh[k], old[k]) || k == forced ? fresh[k]?.DeepClone() : own[k]?.DeepClone());
        return result;
    }
}
