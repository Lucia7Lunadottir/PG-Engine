using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Import;

/// <summary>
/// Поля одной страницы схемы (материал, модель…) из описания, которое движок пишет при сборке
/// (editor/pg_editor/data/generated/settings.json: {страница: {поле: {kind, default}}}) — второй копии схемы нет.
/// <see cref="Fill"/> — недостающие и неправильные значения заменить на значения по умолчанию (как field_rules.fill).
/// </summary>
public sealed class FieldDefaults(JsonObject fields)
{
    private static readonly string[] Stateless = ["header", "button"];

    /// <summary>Страница page из описания схемы (settings.json).</summary>
    public static FieldDefaults Page(string settingsJson, string page) =>
        new(JsonNode.Parse(File.ReadAllText(settingsJson))?[page] as JsonObject ?? []);

    /// <summary>Значения по умолчанию всех полей: так выглядит только что добавленный компонент (field_rules.defaults).</summary>
    public JsonObject Defaults()
    {
        var result = new JsonObject();
        foreach (var (name, about) in fields)
            if (!Stateless.Contains((about?["kind"] as JsonValue)?.GetValue<string>() ?? "")) result[name] = about?["default"]?.DeepClone();
        return result;
    }

    /// <summary>Есть ли такое поле.</summary>
    public bool Has(string name) => fields.ContainsKey(name);

    public JsonObject Fill(JsonObject values)
    {
        var result = (JsonObject)values.DeepClone();
        foreach (var (name, about) in fields)
        {
            var kind = (about?["kind"] as JsonValue)?.GetValue<string>() ?? "";
            if (Stateless.Contains(kind)) continue;
            var fallback = about?["default"];
            if (kind == "int" && result[name] is JsonValue number && number.GetValueKind() == JsonValueKind.Number && number.TryGetValue(out double whole))
                result[name] = (long)Math.Round(whole, MidpointRounding.ToEven);   // дробное в целом поле — округлить (Python выбрасывал: Priority 0 → 10)
            else if (!Valid(result[name], kind, fallback)) result[name] = fallback?.DeepClone();
        }
        return result;
    }

    private static bool Valid(JsonNode? value, string kind, JsonNode? fallback)
    {
        bool Number(JsonNode? v) => v is JsonValue j && j.GetValueKind() == JsonValueKind.Number;
        if (kind is "vec2" or "vec3") return value is JsonArray a && a.Count == kind[^1] - '0' && a.All(Number);
        if (kind == "list") return value is JsonArray;
        if (kind == "json") return true;                                         // свои данные компонента (ButtonLooks.States): любой JSON
        if (kind == "float") return Number(value);
        if (value is null || fallback is null) return value is null && fallback is null;
        var (have, want) = (value.GetValueKind(), fallback.GetValueKind());
        if (have is JsonValueKind.True or JsonValueKind.False) return want is JsonValueKind.True or JsonValueKind.False;
        if (have == JsonValueKind.Number && want == JsonValueKind.Number)           // int-поле: дробное не подходит (как type() в Python)
            return value.ToJsonString().Contains('.') == fallback.ToJsonString().Contains('.');
        return have == want;
    }
}
