using System.Text.Json;
using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace PG.Rendering;

/// <summary>Держит сцену Stride такой же, как сцена PG Engine.</summary>
public sealed class SceneView(Scene scene, IReadOnlyList<IComponentView> views)
{
    private readonly Dictionary<string, Entity> entities = [];
    private readonly Dictionary<string, EntityRecord> shown = [];
    /// <summary>Что вид добавил объекту: компоненты и дочерние объекты (лампа света 2D висит перед плоскостью ребёнком).</summary>
    private readonly Dictionary<(string, IComponentView), (EntityComponent[] Components, Entity[] Children)> parts = [];
    private readonly Dictionary<string, Entity> resting = [];        // убранные копии префабов: ждут следующего раза
    private IReadOnlyList<IWorldView> worldViews = [];

    public SceneRecords Records { get; } = new();

    /// <summary>Меняется, когда объект появился или исчез.</summary>
    public int Version { get; private set; }

    /// <summary>Меняется при любой правке сцены (место, поля, включение): по нему декали знают, что пора перерезать.</summary>
    public int Edits { get; private set; }

    public Entity? Find(string id) => entities.GetValueOrDefault(id);

    public void Clear()
    {
        foreach (var id in entities.Keys.ToArray()) Remove(id);
        DropResting();
        shown.Clear();
        parts.Clear();
        Records.Clear();
    }

    public void Apply(JsonElement changes)
    {
        Edits++;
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
        DropResting();
        foreach (var (id, record) in Records.All)
            if (record.Components.ContainsKey(component))
            {
                Show(id, record, everything: true);
                Attach(id, entities[id]);
            }
    }

    /// <summary>Включить или выключить объект. false — он и так такой.</summary>
    public bool SetActive(string id, bool on)
    {
        if (!Records.All.TryGetValue(id, out var record) || record.Active == on) return false;
        Edits++;
        Records.Put(id, record with { Active = on });
        if (shown.ContainsKey(id)) shown[id] = Records.All[id];
        foreach (var one in Below(id))
            if (entities.TryGetValue(one, out var entity)) Attach(one, entity);
        ShowWorld();
        return true;
    }

    /// <summary>Объект и все, кто в нём лежит.</summary>
    public IReadOnlyList<string> Below(string id)
    {
        var result = new List<string> { id };
        var children = Records.All.Where(r => r.Value.Parent is not null).ToLookup(r => r.Value.Parent!, r => r.Key);
        for (int i = 0; i < result.Count && i < 100_000; i++) result.AddRange(children[result[i]]);
        return result;
    }

    /// <summary>Анимация поменяла поля объекта.</summary>
    public void Change(string id, EntityRecord record)
    {
        if (!entities.TryGetValue(id, out var entity)) return;
        Edits++;
        Records.Put(id, record);
        Show(id, record);
        Attach(id, entity);
        if (worldViews.Any(v => record.Components.ContainsKey(v.Component))) ShowWorld();
    }

    /// <summary>Появилась копия префаба. Если такая уже была, она просто снова видна.</summary>
    public void Wake(string id, EntityRecord record)
    {
        Edits++;
        Records.Put(id, record);
        if (resting.Remove(id, out var entity))
        {
            entities[id] = entity;
            Version++;
            SetVisible(entity, true);
        }
        if (!ReferenceEquals(shown.GetValueOrDefault(id), record)) Show(id, record);
    }

    /// <summary>Поставить к родителю: когда все части копии уже есть.</summary>
    public void Join(string id) => Attach(id, entities[id]);

    /// <summary>Убрать копию так, чтобы её можно было вернуть.</summary>
    public void Rest(string id)
    {
        Edits++;
        Records.Put(id, null);
        if (!entities.Remove(id, out var entity)) return;
        Version++;
        SetVisible(entity, false);
        resting[id] = entity;
    }

    private static void SetVisible(Entity entity, bool on)
    {
        for (int i = 0; i < entity.Components.Count; i++)
        {
            if (entity.Components[i] is ActivableEntityComponent part) part.Enabled = on;
            else if (entity.Components[i] is Animation.BatchedModel model) model.Visible = on;
        }
    }

    private void DropResting()
    {
        foreach (var id in resting.Keys.ToArray())
        {
            entities[id] = resting[id];
            Remove(id);
        }
        resting.Clear();
    }

    public void UseWorldViews(IReadOnlyList<IWorldView> value)
    {
        worldViews = value;
        ShowWorld();
    }

    public void ShowWorld()
    {
        foreach (var view in worldViews) view.Show(Records.First(view.Component));
    }

    public void Remove(string id)
    {
        shown.Remove(id);
        if (!entities.Remove(id, out var entity)) return;
        Version++;
        foreach (var view in views) Drop(id, view, entity);      // иначе пачки и LOD помнили бы удалённый объект вечно
        foreach (var child in entity.GetChildren().ToArray()) child.Transform.Parent = null;
        Detach(entity);
    }

    /// <summary>
    /// Пересоздаётся только то, что правда изменилось: если объект просто двигают, его модель остаётся той же,
    /// и видеокарте не приходится готовить её заново.
    /// </summary>
    private void Show(string id, EntityRecord record, bool everything = false)
    {
        if (!entities.TryGetValue(id, out var entity))
        {
            entities[id] = entity = new Entity(id);
            Version++;
        }
        var old = shown.GetValueOrDefault(id);
        if (everything || old is null || !Same(old, record, "Transform")) Place(entity, record);
        foreach (var view in views)
        {
            if (!everything && old is not null && Same(old, record, view.Component)) continue;
            Drop(id, view, entity);
            if (!record.Components.TryGetValue(view.Component, out var values)) continue;
            var before = entity.Components.ToHashSet();
            var kids = entity.GetChildren().ToHashSet();
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            view.Show(entity, new ComponentReader(values));
            if (ShowTimes is { } times)
                times[view.Component] = times.GetValueOrDefault(view.Component) + (long)System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            parts[(id, view)] = (entity.Components.Where(c => !before.Contains(c)).ToArray(), entity.GetChildren().Where(c => !kids.Contains(c)).ToArray());
        }
        shown[id] = record;
    }

    /// <summary>Убрать то, что вид добавил объекту: его поле поменяли или компонент сняли.</summary>
    private void Drop(string id, IComponentView view, Entity entity)
    {
        if (!parts.Remove((id, view), out var gone)) return;
        foreach (var part in gone.Components)
        {
            (part as Animation.BatchedModel)?.Stir();
            entity.Remove(part);
        }
        foreach (var child in gone.Children) child.Transform.Parent = null;
    }

    /// <summary>Пока не null — сколько миллисекунд ушло на показ каждого компонента (загрузка сцены, 17.12).</summary>
    public Dictionary<string, long>? ShowTimes { get; set; }

    private static bool Same(EntityRecord a, EntityRecord b, string component)
    {
        bool hasA = a.Components.TryGetValue(component, out var x), hasB = b.Components.TryGetValue(component, out var y);
        return hasA == hasB && (!hasA || x.GetRawText() == y.GetRawText());
    }

    /// <summary>Поставить объект туда, где он стоит в сцене.</summary>
    public void PlaceBack(string id)
    {
        if (entities.TryGetValue(id, out var entity) && Records.All.TryGetValue(id, out var record))
            Place(entity, record);
    }

    private static void Place(Entity entity, EntityRecord record)
    {
        var t = record.Components.TryGetValue("Transform", out var json)
            ? PG.Core.Transform.Read(new ComponentReader(json))
            : PG.Core.Transform.Identity;
        entity.Transform.Position = t.Position.ToStride();
        // ландшафт всегда стоит ровно
        bool flat = record.Components.ContainsKey("Terrain");
        entity.Transform.Rotation = flat ? Quaternion.Identity : t.Rotation.ToStride();
        entity.Transform.Scale = flat ? Vector3.One : t.Scale.ToStride();
        entity.Get<Animation.BatchedModel>()?.Stir();
    }

    /// <summary>Габариты модели объекта в его собственных координатах.</summary>
    public BoundingBox? BoxOf(string id)
    {
        if (entities.GetValueOrDefault(id)?.Get<Animation.BatchedModel>() is { } batched)
            return new BoundingBox(batched.File.Min.ToStride(), batched.File.Max.ToStride());
        if (entities.GetValueOrDefault(id)?.Get<ModelComponent>()?.Model is not { Meshes.Count: > 0 } model)
            return null;
        if (model.BoundingBox.Maximum != model.BoundingBox.Minimum && model.BoundingBox.Maximum.X >= model.BoundingBox.Minimum.X)
            return model.BoundingBox;
        var box = model.Meshes[0].BoundingBox;
        foreach (var mesh in model.Meshes) box = BoundingBox.Merge(box, mesh.BoundingBox);
        return box;
    }

    private void Attach(string id, Entity entity)
    {
        var parentId = Records.All[id].Parent;
        // папка (нет Transform) — только порядок в иерархии, места в мире у неё нет: её дети — как без родителя. Иначе ни один
        // объект в папке не «оседал» в память видеокарты (её 12.12: вся сцена в папках) — ни снимков вдали, ни экономии.
        // Выключенная папка гасит детей по записям (Records.IsActive), родитель для этого не нужен
        bool place = parentId is not null && Records.All.TryGetValue(parentId, out var above) && above.Components.ContainsKey("Transform");
        var parent = place ? entities.GetValueOrDefault(parentId!) : null;
        bool active = Records.IsActive(id), loose = active && parent is null && IsLoose(entity);
        var home = parent is null && !loose ? scene : null;
        if (entity.Get<Animation.BatchedModel>() is { } model && model.Loose != loose)
        {
            model.Stir();
            model.Loose = loose;
        }
        if (!active) Detach(entity);
        else if (entity.Transform.Parent != parent?.Transform || (parent is null && entity.Scene != home))
        {
            Detach(entity);
            if (parent is null) entity.Scene = home;
            else
            {
                Anchor(parent);
                entity.Transform.Parent = parent.Transform;
            }
        }
    }

    /// <summary>Одинокая модель из пачки: Stride о ней знать незачем.</summary>
    private static bool IsLoose(Entity entity) =>
        entity.Components.Count == 2 && entity.Transform.Children.Count == 0 && entity.Get<Animation.BatchedModel>() is not null;

    /// <summary>К объекту сейчас что-то прикрепят: пусть Stride о нём знает.</summary>
    public void Anchor(Entity entity)
    {
        if (entity.Get<Animation.BatchedModel>() is not { Loose: true } model) return;
        model.Stir();
        model.Loose = false;
        entity.Scene = scene;
    }

    /// <summary>Объект включён и виден миру.</summary>
    public bool IsShown(Entity entity) => entity.Scene is not null || entity.Get<Animation.BatchedModel>() is { Loose: true };

    private static void Detach(Entity entity)
    {
        entity.Get<Animation.BatchedModel>()?.Stir();
        entity.Transform.Parent = null;
        entity.Scene = null;
    }
}
