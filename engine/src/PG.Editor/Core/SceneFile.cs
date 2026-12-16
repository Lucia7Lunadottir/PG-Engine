using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>Файл сцены .pgscene: проверить и починить при чтении, записать так, чтобы сбой не портил старый файл.</summary>
public static class SceneFile
{
    public const int Format = 1;

    /// <summary>Данные из файла → проверенные данные документа. Испорчен — FormatException (открытая сцена не тронута).</summary>
    public static Dictionary<string, JsonObject> Read(string text, IRecordRules rules)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text);
        }
        catch (JsonException e)
        {
            throw new FormatException($"not JSON: {e.Message}", e);
        }
        if (root is not JsonObject raw || !(raw["format"] is JsonValue f && f.TryGetValue<int>(out var format) && format == Format))
            throw new FormatException("unknown scene format");
        if (raw["ui"] is JsonObject ui && raw["scene"] is JsonObject oldScene)          // до 08.12.2026 интерфейс лежал отдельно от сцены
        {
            var merged = Records.Merge(oldScene, UiPresets.FromOld(ui, oldScene.Count));
            raw = Records.With(raw, ("scene", merged));
        }
        var data = new Dictionary<string, JsonObject>();
        foreach (var (name, section) in Sections.All)
        {
            var node = raw[name]?.DeepClone() ?? new JsonObject();
            if (node is not JsonObject items || items.Any(e => e.Value is not JsonObject)) throw new FormatException($"bad section: {name}");
            try
            {
                section.Repair(items, rules);
            }
            catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or ArgumentException or NullReferenceException or FormatException)
            {
                throw new FormatException($"bad data in {name}: {e.Message}", e);
            }
            data[name] = items;
        }
        return data;
    }

    /// <summary>Текст файла: формат и разделы, которые пишутся в сцену, — как у Python байт в байт.</summary>
    public static string Text(IReadOnlyDictionary<string, JsonObject> data)
    {
        var raw = new JsonObject { ["format"] = Format };
        foreach (var (name, items) in data)
            if (Sections.All.TryGetValue(name, out var section) && section.InSceneFile) raw[name] = section.Saved(items).DeepClone();
        return PyJson.Write(raw);
    }

    /// <summary>Записать рядом и подменить: сбой посреди записи не портит старый файл.</summary>
    public static void Write(string path, IReadOnlyDictionary<string, JsonObject> data)
    {
        var temporary = path + ".saving";
        File.WriteAllText(temporary, Text(data), new UTF8Encoding(false));
        File.Move(temporary, path, overwrite: true);
    }
}
