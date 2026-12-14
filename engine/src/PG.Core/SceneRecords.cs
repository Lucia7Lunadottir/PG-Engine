using System.Text.Json;

namespace PG.Core;

/// <summary>Все объекты сцены.</summary>
public sealed class SceneRecords
{
    private const int MaxDepth = 1000;      // испорченный файл с кругом родителей не должен завесить движок
    private readonly Dictionary<string, EntityRecord> records = [];

    public IReadOnlyDictionary<string, EntityRecord> All => records;

    private readonly Dictionary<string, List<KeyValuePair<string, EntityRecord>>> found = [];

    /// <summary>Все объекты с этим компонентом. Список помнится до следующей правки сцены: спрашивать можно каждый кадр.</summary>
    public IReadOnlyList<KeyValuePair<string, EntityRecord>> With(string component)
    {
        if (!found.TryGetValue(component, out var list))
            found[component] = list = records.Where(r => r.Value.Components.ContainsKey(component)).ToList();
        return list;
    }

    public void Clear()
    {
        records.Clear();
        found.Clear();
    }

    /// <summary>Добавить готовую запись (копия префаба в игре) или убрать (null).</summary>
    public void Put(string id, EntityRecord? record)
    {
        if (records.Remove(id, out var old)) Forget(old);
        if (record is null) return;
        records[id] = record;
        Forget(record);
    }

    private void Forget(EntityRecord record)
    {
        foreach (var pair in record.Pairs) found.Remove(pair.Key);
    }

    /// <summary>changes: {id: запись или null для удаления}.</summary>
    public void Apply(JsonElement changes)
    {
        found.Clear();
        foreach (var change in changes.EnumerateObject())
        {
            if (change.Value.ValueKind == JsonValueKind.Null) records.Remove(change.Name);
            else records[change.Name] = EntityRecord.Parse(change.Value);
        }
    }

    /// <summary>Компонент первого включённого объекта, у которого он есть.</summary>
    public ComponentReader? First(string component)
    {
        foreach (var (id, record) in records)
            if (record.Components.TryGetValue(component, out var values) && IsActive(id))
                return new ComponentReader(values);
        return null;
    }

    /// <summary>Включён сам объект и все его родители.</summary>
    public bool IsActive(string id)
    {
        var record = records.GetValueOrDefault(id);
        for (int depth = 0; record is not null && depth < MaxDepth; depth++)
        {
            if (!record.Active) return false;
            record = record.Parent is null ? null : records.GetValueOrDefault(record.Parent);
        }
        return true;
    }
}
