using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>
/// Сохранить и загрузить игру (её 11.12, «сохранение партии»): <c>SaveGame.Save("slot1")</c>, <c>SaveGame.Load("slot1")</c>.
/// Сохраняется у каждого объекта сцены место, поворот, размер, включён ли он, и поля компонентов из кода игры и
/// «Логики» — числа, галочки, текст, векторы, перечисления, ссылки на объекты (все, и скрытые: здоровье, счёт); у
/// пошаговки — чей ход, раунд и оставшиеся очки. Объекты, которых при сохранении уже не было (павшие), при загрузке
/// убираются. Созданные игрой копии префабов (Spawn) не возвращаются — их создаёт заново сама игра.
/// Файл — Saves/слот.json рядом с настройками игрока (Prefs).
/// </summary>
public static class SaveGame
{
    /// <summary>Записать. false — некуда (игра без папки настроек) или не вышло.</summary>
    public static bool Save(string slot = "save") => World.Current is { } world && Write(slot, world.Snapshot());

    /// <summary>Загрузить. false — такого сохранения нет.</summary>
    public static bool Load(string slot = "save")
    {
        if (World.Current is not { } world || Read(slot) is not { } saved) return false;
        world.Restore(saved);
        return true;
    }

    /// <summary>Есть ли сохранение в этом слоте (кнопка «Продолжить»).</summary>
    public static bool Has(string slot = "save") => File.Exists(PathOf(slot));

    public static void Delete(string slot = "save")
    {
        if (PathOf(slot) is { Length: > 0 } path) File.Delete(path);
    }

    /// <summary>Стереть все сохранения: «Новая игра».</summary>
    public static void DeleteAll()
    {
        if (Prefs.Folder is not { } folder || !Directory.Exists(Path.Combine(folder, "Saves"))) return;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(folder, "Saves"), "*.json")) File.Delete(file);
    }

    private static string PathOf(string slot) =>
        Prefs.Folder is { } folder ? Path.Combine(folder, "Saves", string.Concat(slot.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_')) + ".json") : "";

    private static bool Write(string slot, JsonObject data)
    {
        var path = PathOf(slot);
        if (path.Length == 0) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".new", data.ToJsonString());              // сначала рядом: выключили посреди записи — старое цело
            File.Move(path + ".new", path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"save: {e.Message}");
            return false;
        }
    }

    private static JsonObject? Read(string slot)
    {
        try
        {
            return File.Exists(PathOf(slot)) ? JsonNode.Parse(File.ReadAllText(PathOf(slot))) as JsonObject : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"save: {e.Message}");
            return null;
        }
    }
}

/// <summary>Снимок мира для SaveGame: объекты по номерам сцены, их место и поля компонентов.</summary>
public sealed partial class World
{
    private const BindingFlags AllFields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    /// <summary>Чьи поля сохраняются: компоненты из кода игры и «Логики», и пошаговки (у движка — свои внутренности).</summary>
    private static bool Saved(Type type) => type.Assembly != typeof(World).Assembly || type == typeof(TurnManager) || type == typeof(TurnUnit);

    internal JsonObject Snapshot()
    {
        var objects = new JsonObject();
        foreach (var (id, entity) in entities)
        {
            if (entity.IsNull || !entity.HasComponent<Transform>()) continue;
            var t = entity.GetComponent<Transform>();
            var parts = new JsonObject();
            foreach (var (name, about) in known)
                if (Saved(about.Type) && Take(entity, name) is { } box && Fields(box) is { Count: > 0 } fields)
                    parts[name] = fields;
            objects[id] = new JsonObject
            {
                ["t"] = new JsonArray(t.Position.X, t.Position.Y, t.Position.Z, t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W, t.Scale.X, t.Scale.Y, t.Scale.Z),
                ["on"] = entity.Enabled,
                ["c"] = parts,
            };
        }
        return new JsonObject { ["format"] = 1, ["objects"] = objects };
    }

    internal void Restore(JsonObject saved)
    {
        if (saved["objects"] is not JsonObject objects) return;
        foreach (var (id, entity) in entities.ToList())
        {
            if (entity.IsNull) continue;
            if (objects[id] is not JsonObject one)
            {
                Destroy(entity);                            // при сохранении его уже не было
                continue;
            }
            if (one["t"] is JsonArray t && t.Count == 10 && entity.HasComponent<Transform>())
            {
                float F(int i) => t[i]?.GetValue<float>() ?? 0;
                ref var place = ref entity.GetComponent<Transform>();
                (place.Position, place.Rotation, place.Scale) = (new(F(0), F(1), F(2)), new(F(3), F(4), F(5), F(6)), new(F(7), F(8), F(9)));
            }
            if (one["on"] is JsonValue on && on.GetValue<bool>() != entity.Enabled) AskActive(id, on.GetValue<bool>());     // как SetActive: и мир, и картинка
            if (one["c"] is not JsonObject parts) continue;
            foreach (var (name, fields) in parts)
                if (fields is JsonObject values && Take(entity, name) is { } box)
                {
                    Fill(box, values);
                    Give(entity, name, box);
                }
        }
    }

    private JsonObject Fields(object box)
    {
        var json = new JsonObject();
        foreach (var field in box.GetType().GetFields(AllFields))
            if (ToJson(field.GetValue(box)) is { } value) json[field.Name] = value;
        return json;
    }

    private void Fill(object box, JsonObject values)
    {
        foreach (var field in box.GetType().GetFields(AllFields))
            if (values[field.Name] is { } value && FromJson(value, field.FieldType) is { } read)
                field.SetValue(box, read);
    }

    private JsonNode? ToJson(object? value) => value switch
    {
        float or int or bool or string => JsonValue.Create(value),
        Enum e => JsonValue.Create(e.ToString()),
        Vector3 v => new JsonArray(v.X, v.Y, v.Z),
        Vector2 v => new JsonArray(v.X, v.Y),
        Quaternion q => new JsonArray(q.X, q.Y, q.Z, q.W),
        ObjectLink link => JsonValue.Create(link.Exists && ids.TryGetValue(link.Entity.Id, out var id) ? id : ""),
        Array list => new JsonArray([.. list.Cast<object?>().Select(ToJson)]),                       // массивы «Логики»: цели, очки
        System.Collections.IDictionary map when map.GetType().GetGenericArguments() is [var key, _] && key == typeof(string) =>
            new JsonObject(map.Keys.Cast<string>().Select(k => KeyValuePair.Create(k, ToJson(map[k])))),    // словари Text→…
        _ => null,                                          // ссылки на классы — не сохраняем
    };

    private Array ArrayOf(Type element, JsonArray items)
    {
        var array = Array.CreateInstance(element, items.Count);
        for (int i = 0; i < items.Count; i++)
            if (items[i] is { } item && FromJson(item, element) is { } value) array.SetValue(value, i);
        return array;
    }

    private object? MapOf(Type type, JsonObject pairs)
    {
        if (type.GetGenericArguments() is not [var key, var value] || key != typeof(string)) return null;
        var map = (System.Collections.IDictionary)Activator.CreateInstance(type)!;
        foreach (var (name, item) in pairs)
            if (item is not null && FromJson(item, value) is { } read) map[name] = read;
        return map;
    }

    private object? FromJson(JsonNode node, Type type)
    {
        try
        {
            float F(int i) => node[i]?.GetValue<float>() ?? 0;
            return type switch
            {
                _ when type == typeof(float) => node.GetValue<float>(),
                _ when type == typeof(int) => node.GetValue<int>(),
                _ when type == typeof(bool) => node.GetValue<bool>(),
                _ when type == typeof(string) => node.GetValue<string>(),
                _ when type.IsEnum => Enum.TryParse(type, node.GetValue<string>(), out var e) ? e : null,
                _ when type == typeof(Vector3) => new Vector3(F(0), F(1), F(2)),
                _ when type == typeof(Vector2) => new Vector2(F(0), F(1)),
                _ when type == typeof(Quaternion) => new Quaternion(F(0), F(1), F(2), F(3)),
                _ when type == typeof(ObjectLink) => new ObjectLink(Find(node.GetValue<string>()) ?? default),
                _ when type.IsArray && node is JsonArray items => ArrayOf(type.GetElementType()!, items),
                _ when type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>) && node is JsonObject pairs => MapOf(type, pairs),
                _ => null,
            };
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            return null;                                    // поле поменяло тип с прошлого сохранения — остаётся как есть
        }
    }
}
