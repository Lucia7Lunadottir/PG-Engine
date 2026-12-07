using System.Text.Json;
using PG.Core;
using Stride.Engine;

namespace PG.Rendering;

/// <summary>Держит сцену Stride такой же, как сцена PG Engine.</summary>
public sealed class SceneView(Scene scene, IReadOnlyList<IComponentView> views)
{
    private readonly Dictionary<string, Entity> entities = [];
    private IReadOnlyList<IWorldView> worldViews = [];

    public SceneRecords Records { get; } = new();

    public Entity? Find(string id) => entities.GetValueOrDefault(id);

    public void Clear()
    {
        foreach (var entity in entities.Values) Detach(entity);
        entities.Clear();
        Records.Clear();
    }

    public void Apply(JsonElement changes)
    {
        Records.Apply(changes);
        foreach (var change in changes.EnumerateObject())
        {
            if (Records.All.TryGetValue(change.Name, out var record)) Show(change.Name, record);
            else Remove(change.Name);
        }
        // родитель может прийти позже ребёнка, поэтому связываем в конце
        foreach (var (id, entity) in entities) Attach(id, entity);
        ShowWorld();
    }

    /// <summary>Показать заново всё с этим компонентом: изменился материал или модель.</summary>
    public void Refresh(string component)
    {
        foreach (var (id, record) in Records.All)
            if (record.Components.ContainsKey(component)) Show(id, record);
    }

    public void UseWorldViews(IReadOnlyList<IWorldView> value)
    {
        worldViews = value;
        ShowWorld();
    }

    private void ShowWorld()
    {
        foreach (var view in worldViews) view.Show(Records.First(view.Component));
    }

    public void Remove(string id)
    {
        if (!entities.Remove(id, out var entity)) return;
        foreach (var child in entity.GetChildren().ToArray()) child.Transform.Parent = null;
        Detach(entity);
    }

    private void Show(string id, EntityRecord record)
    {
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

    private void Attach(string id, Entity entity)
    {
        var parentId = Records.All[id].Parent;
        var parent = parentId is null ? null : entities.GetValueOrDefault(parentId)?.Transform;
        var home = parent is null ? scene : null;

        if (!Records.IsActive(id)) Detach(entity);
        else if (entity.Transform.Parent != parent || (home is not null && entity.Scene != home))
        {
            Detach(entity);
            if (parent is not null) entity.Transform.Parent = parent;
            else entity.Scene = home;
        }
    }

    private static void Detach(Entity entity)
    {
        entity.Transform.Parent = null;
        entity.Scene = null;
    }
}
