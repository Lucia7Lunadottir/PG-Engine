using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>Игровой мир: объекты, их компоненты и системы.</summary>
public sealed class World : IDisposable
{
    /// <summary>Больше шести потоков не ускоряют, а все шестнадцать замедляют (замер 07.12.2026, docs/PLAN.md).</summary>
    private const int MaxThreads = 6;

    private readonly ParallelJobRunner threads = new(Math.Clamp(Environment.ProcessorCount / 2, 1, MaxThreads));
    private readonly List<ISystem> systems;
    private readonly Dictionary<string, Entity> entities = [];

    /// <summary>Время. Поле, а не свойство: системы читают его по ссылке.</summary>
    public Time Time;

    public EntityStore Store { get; }

    /// <summary>Система упала: её имя и ошибка. После этого она больше не запускается.</summary>
    public event Action<string, Exception>? Failed;

    public World(GameCode code)
    {
        Store = new EntityStore { JobRunner = threads };
        systems = code.Systems.Select(create => create()).OrderBy(s => s.Order).ThenBy(s => s.Name, StringComparer.Ordinal).ToList();
        foreach (var system in systems) system.Start(this);
    }

    public Entity? Find(string id) => entities.TryGetValue(id, out var entity) ? entity : null;

    public void Load(SceneRecords scene, GameCode code)
    {
        var known = code.Components.ToDictionary(c => c.Name);
        foreach (var (id, record) in scene.All)
        {
            if (!scene.IsActive(id) || !record.Components.TryGetValue("Transform", out var place)) continue;
            var t = PG.Core.Transform.Read(new ComponentReader(place));
            var entity = entities[id] = Store.CreateEntity();
            entity.AddComponent(new Transform { Position = t.Position, Rotation = t.Rotation, Scale = t.Scale });
            foreach (var (name, values) in record.Components)
                if (known.TryGetValue(name, out var component))
                    component.Add(entity, new ComponentReader(values));
        }
    }

    /// <summary>Один кадр игры.</summary>
    public void Step(float delta)
    {
        Time.Delta = delta;
        Time.Total += delta;
        for (int i = 0; i < systems.Count; i++)
        {
            try
            {
                systems[i].Run();
            }
            catch (Exception e)
            {
                var broken = systems[i];
                systems.RemoveAt(i--);
                Failed?.Invoke(broken.Name, e);
            }
        }
    }

    /// <summary>Обойти объекты сцены, которые ещё живы.</summary>
    public IEnumerable<(string Id, Entity Entity)> Entities()
    {
        foreach (var (id, entity) in entities)
            if (!entity.IsNull) yield return (id, entity);
    }

    public void Dispose() => threads.Dispose();
}
