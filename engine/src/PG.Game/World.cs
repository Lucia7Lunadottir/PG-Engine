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
    private readonly Action<InputActions> readInput;
    private readonly Dictionary<string, GameComponent> known;
    private readonly Dictionary<string, Entity> entities = [];
    private readonly Dictionary<string, EntityRecord> shown = [];
    private readonly Dictionary<int, string> ids = [];
    private readonly System.Collections.Concurrent.ConcurrentQueue<SpawnOrder> spawns = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<Entity> doomed = new();      // системы работают в нескольких потоках

    /// <summary>Время. Поле, а не свойство: системы читают его по ссылке.</summary>
    public Time Time;

    public EntityStore Store { get; }

    public InputActions Input { get; } = new();

    /// <summary>Мир, в котором сейчас играют: по нему ObjectLink находит объекты.</summary>
    public static World? Current { get; set; }

    /// <summary>Куда смотрит виртуальная камера, в радианах вокруг вертикали: герой идёт относительно неё. null — снимает своя камера героя.</summary>
    public float? ViewYaw { get; set; }

    public IPhysics? Physics { get; set; }

    /// <summary>Система упала: её имя и ошибка. После этого она больше не запускается.</summary>
    public event Action<string, Exception>? Failed;

    /// <summary>Игра сама убрала эти объекты.</summary>
    public event Action<IReadOnlyList<string>>? Destroyed;

    /// <summary>Игра просит поставить копии префабов.</summary>
    public event Action<IReadOnlyList<SpawnOrder>>? Spawning;

    /// <summary>Файлы .pgdata.</summary>
    public DataStore Data { get; }

    public LayerSet Layers { get; set; } = new([], []);

    public World(GameCode code)
    {
        readInput = code.ReadInput;
        Data = new DataStore(code.DataTypes);
        known = [];
        foreach (var component in code.Components) known.TryAdd(component.Name, component);      // движок главнее, как и в «Свойствах»
        Store = new EntityStore { JobRunner = threads };
        systems = code.Systems.Select(create => create()).OrderBy(s => s.Order).ThenBy(s => s.Name, StringComparer.Ordinal).ToList();
        foreach (var system in systems) system.Start(this);
    }

    public Entity? Find(string id) => entities.TryGetValue(id, out var entity) ? entity : null;

    public string NameOf(Entity entity) => RecordOf(entity)?.Name ?? "";

    /// <summary>Убрать объект в конце кадра.</summary>
    public void Destroy(Entity entity) => doomed.Enqueue(entity);

    /// <summary>Поставить копию префаба в конце кадра.</summary>
    public void Spawn(SpawnOrder order) => spawns.Enqueue(order);

    private void SpawnAsked()
    {
        if (spawns.IsEmpty) return;
        var list = new List<SpawnOrder>();
        while (spawns.TryDequeue(out var order)) list.Add(order);
        Spawning?.Invoke(list);
    }

    public string LayerOf(Entity entity) => RecordOf(entity)?.Layer ?? Layer.Usual;

    public IReadOnlyList<string> TagsOf(Entity entity) => RecordOf(entity)?.Tags ?? [];

    /// <summary>Объекты с меткой, в порядке списка объектов.</summary>
    public IReadOnlyList<ObjectLink> Tagged(string tag) =>
        shown.Where(r => r.Value.Tags.Contains(tag)).OrderBy(r => r.Value.Order).Select(r => new ObjectLink(r.Key)).Where(l => l.Exists).ToList();

    private EntityRecord? RecordOf(Entity entity) => !entity.IsNull && ids.TryGetValue(entity.Id, out var id) ? shown.GetValueOrDefault(id) : null;

    private void DestroyDoomed()
    {
        if (doomed.IsEmpty) return;
        var gone = new List<string>();
        while (doomed.TryDequeue(out var entity))
            if (!entity.IsNull && ids.TryGetValue(entity.Id, out var id) && !gone.Contains(id)) AddTree(id, gone);
        if (gone.Count == 0) return;
        foreach (var id in gone) Put(id, null);
        Destroyed?.Invoke(gone);
    }

    private void AddTree(string id, List<string> list)
    {
        list.Add(id);
        foreach (var (child, record) in shown)
            if (record.Parent == id && !list.Contains(child)) AddTree(child, list);
    }

    public void Load(SceneRecords scene)
    {
        foreach (var (id, record) in scene.All)
            if (scene.IsActive(id)) Put(id, record);
    }

    /// <summary>
    /// Объект добавили, изменили или убрали (null) в редакторе. Меняются только те компоненты, которые
    /// правда изменились: если подкрутили скорость, объект не прыгнет на старое место.
    /// </summary>
    public void Put(string id, EntityRecord? record)
    {
        var old = shown.GetValueOrDefault(id);
        if (record is null || !record.Components.ContainsKey("Transform"))
        {
            if (entities.Remove(id, out var gone) && !gone.IsNull)
            {
                Physics?.Remove(gone);
                ids.Remove(gone.Id);
                gone.DeleteEntity();
            }
            shown.Remove(id);
            return;
        }
        if (!entities.TryGetValue(id, out var entity))
        {
            entity = entities[id] = Store.CreateEntity();
            ids[entity.Id] = id;
            old = null;
        }
        if (entity.IsNull) return;          // игра сама удалила этот объект
        foreach (var (name, values) in record.Components)
            if (old is null || !old.Components.TryGetValue(name, out var before) || before.GetRawText() != values.GetRawText())
                PutComponent(entity, name, new ComponentReader(values));
        foreach (var name in old?.Components.Keys ?? [])
            if (!record.Components.ContainsKey(name) && known.TryGetValue(name, out var component))
                component.Remove(entity);
        shown[id] = record;
    }

    private void PutComponent(Entity entity, string name, ComponentReader values)
    {
        if (name == "Transform")
        {
            var t = PG.Core.Transform.Read(values);
            entity.AddComponent(new Transform { Position = t.Position, Rotation = t.Rotation, Scale = t.Scale });
        }
        else if (known.TryGetValue(name, out var component)) component.Put(entity, values);
    }

    /// <summary>Один кадр игры.</summary>
    public void Step(float delta)
    {
        Time.Delta = delta;
        Time.Total += delta;
        Input.Update(delta);
        readInput(Input);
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
        SpawnAsked();
        DestroyDoomed();
        Physics?.Step(delta);
    }

    /// <summary>Обойти объекты сцены, которые ещё живы.</summary>
    public IEnumerable<(string Id, Entity Entity)> Entities()
    {
        foreach (var (id, entity) in entities)
            if (!entity.IsNull) yield return (id, entity);
    }

    public void Dispose()
    {
        if (Current == this) Current = null;
        Physics?.Dispose();
        threads.Dispose();
    }
}
