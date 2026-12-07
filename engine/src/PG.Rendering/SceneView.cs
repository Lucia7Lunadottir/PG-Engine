using System.Text.Json;
using PG.Core;
using Stride.Engine;

namespace PG.Rendering;

/// <summary>Держит сцену Stride такой же, как сцена PG Engine.</summary>
public sealed class SceneView(Scene scene, IReadOnlyList<IComponentView> views)
{
    private readonly Dictionary<string, EntityRecord> records = [];
    private readonly Dictionary<string, Entity> entities = [];

    public void Clear()
    {
        foreach (var entity in entities.Values) Detach(entity);
        records.Clear();
        entities.Clear();
    }

    /// <summary>changes: {id: запись или null для удаления}.</summary>
    public void Apply(JsonElement changes)
    {
        foreach (var change in changes.EnumerateObject())
        {
            if (change.Value.ValueKind == JsonValueKind.Null) Remove(change.Name);
            else Put(change.Name, EntityRecord.Parse(change.Value));
        }
        // родитель может прийти позже ребёнка, поэтому связываем в конце
        foreach (var (id, entity) in entities) Attach(entity, records[id]);
    }

    private void Remove(string id)
    {
        records.Remove(id);
        if (!entities.Remove(id, out var entity)) return;
        foreach (var child in entity.GetChildren().ToArray()) child.Transform.Parent = null;
        Detach(entity);
    }

    private void Put(string id, EntityRecord record)
    {
        records[id] = record;
        if (!entities.TryGetValue(id, out var entity)) entities[id] = entity = new Entity(id);

        var t = record.Components.TryGetValue("Transform", out var json)
            ? PG.Core.Transform.Read(new ComponentReader(json))
            : PG.Core.Transform.Identity;
        entity.Transform.Position = t.Position.ToStride();
        entity.Transform.Rotation = t.Rotation.ToStride();
        entity.Transform.Scale = t.Scale.ToStride();

        foreach (var old in entity.Components.Where(c => c is not TransformComponent).ToArray()) entity.Remove(old);
        foreach (var view in views)
            if (record.Components.TryGetValue(view.Component, out var values))
                view.Show(entity, new ComponentReader(values));
    }

    private void Attach(Entity entity, EntityRecord record)
    {
        var parent = record.Parent is not null ? entities.GetValueOrDefault(record.Parent) : null;
        if (!IsActive(record)) Detach(entity);
        else if (parent is not null) { if (entity.Transform.Parent != parent.Transform) { Detach(entity); entity.Transform.Parent = parent.Transform; } }
        else if (entity.Scene != scene || entity.Transform.Parent is not null) { Detach(entity); entity.Scene = scene; }
    }

    private bool IsActive(EntityRecord? record)
    {
        for (int depth = 0; record is not null && depth < 1000; depth++)
        {
            if (!record.Active) return false;
            record = record.Parent is null ? null : records.GetValueOrDefault(record.Parent);
        }
        return true;
    }

    private static void Detach(Entity entity)
    {
        entity.Transform.Parent = null;
        entity.Scene = null;
    }
}
