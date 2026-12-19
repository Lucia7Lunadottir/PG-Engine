using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>Игровой мир: объекты, их компоненты и системы.</summary>
public sealed partial class World : IDisposable
{
    /// <summary>Больше шести потоков не ускоряют, а все шестнадцать замедляют (замер 07.12.2026, docs/plan/PLAN.md).</summary>
    private const int MaxThreads = 6;

    private readonly ParallelJobRunner threads = new(Math.Clamp(Environment.ProcessorCount / 2, 1, MaxThreads));
    private readonly List<ISystem> systems;
    private readonly Action<InputActions> readInput;
    private readonly Dictionary<string, GameComponent> known;
    private readonly Dictionary<string, Entity> entities = [];
    private readonly Dictionary<string, EntityRecord> shown = [];
    private readonly Dictionary<int, string> ids = [];
    private readonly Dictionary<string, List<string>> children = [];
    private readonly List<SpawnOrder> asked = [];
    private readonly System.Collections.Concurrent.ConcurrentQueue<SceneOrder> scenes = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> kept = new();
    private readonly List<string> gone = [];
    private readonly HashSet<string> going = [];
    private readonly System.Collections.Concurrent.ConcurrentQueue<SpawnOrder> spawns = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<Entity> doomed = new();      // системы работают в нескольких потоках

    private readonly WorldLife life;

    /// <summary>Чьи Awake, Start, OnEnable, OnDisable или OnDestroy зовутся сейчас: для систем, которые пишет генератор.</summary>
    public IReadOnlyList<Entity> Lives => life.Now;

    /// <summary>Чей Start звать: компонент, добавленный посреди игры; null — всех (WorldLife.For).</summary>
    public Type? LivesFor => life.For;

    /// <summary>Компонент добавили живому объекту: в начале кадра — его Awake, OnEnable, Start.</summary>
    internal void ComponentAdded(Entity entity, Type part) => life.Added(entity, part);

    /// <summary>Корутины объектов (ObjectLink.StartCoroutine).</summary>
    internal Coroutines Coroutines { get; }

    /// <summary>Время. Поле, а не свойство: системы читают его по ссылке.</summary>
    public Time Time;

    /// <summary>Куда уходит время кадра.</summary>
    public Profiler Profiler { get; set; } = new();

    public EntityStore Store { get; }

    /// <summary>Меняется, когда объект появился или исчез.</summary>
    public int Version { get; private set; }

    public InputActions Input { get; } = new();

    /// <summary>Мир, в котором сейчас играют: по нему ObjectLink находит объекты.</summary>
    public static World? Current { get; set; }

    /// <summary>Куда смотрит виртуальная камера, в радианах вокруг вертикали: герой идёт относительно неё. null — снимает своя камера героя.</summary>
    public float? ViewYaw { get; set; }

    /// <summary>Наклон виртуальной камеры, в радианах (вверх — больше нуля): по нему пегас набирает и теряет высоту. null — снимает своя камера героя.</summary>
    public float? ViewPitch { get; set; }

    /// <summary>Откуда и как смотрит камера кадра и какой ширины кадр к высоте: для луча из курсора (Pointer.Ray). Ставит движок.</summary>
    public PG.Cameras.CameraPose? View { get; set; }
    public float ViewAspect { get; set; } = 16 / 9f;

    /// <summary>Ортокамера: половина высоты кадра в метрах; null — перспектива.</summary>
    public float? ViewOrthographicSize { get; set; }

    /// <summary>Размер картинки игры в пикселях (MainCamera.WorldToScreenPoint).</summary>
    public System.Numerics.Vector2 ViewPixels { get; set; } = new(1920, 1080);

    public IPhysics? Physics { get; set; }

    public IAudio? Sound { get; set; }

    public INavigation? Navigation { get; set; }

    /// <summary>2D-навигация: вид сбоку и вид сверху (NavAgent2D).</summary>
    public INavigation2D? Navigation2D { get; set; }

    public IParticleControl? Particles { get; set; }

    public ILands? Lands { get; set; }

    public IVfxControl? Vfx { get; set; }

    public IRenderControl? Renderer { get; set; }

    public ITimelineControl? Timelines { get; set; }

    /// <summary>Ролики на весь экран (Video.Play).</summary>
    public IVideoControl? Video { get; set; }

    /// <summary>Система упала: её имя и ошибка. После этого она больше не запускается.</summary>
    public event Action<string, Exception>? Failed;

    /// <summary>Игра сама убрала эти объекты.</summary>
    public event Action<IReadOnlyList<string>>? Destroyed;

    /// <summary>Игра просит поставить копии префабов.</summary>
    public event Action<IReadOnlyList<SpawnOrder>>? Spawning;

    /// <summary>Игра просит другую сцену.</summary>
    public event Action<SceneOrder>? SceneAsked;

    /// <summary>Сцены, которые сейчас в игре.</summary>
    public IReadOnlyList<string> LoadedScenes { get; set; } = [];

    private readonly List<(Entity Self, string Name)> said = [];

    /// <summary>События клипов с прошлого кадра.</summary>
    public IReadOnlyList<(Entity Self, string Name)> AnimationEvents => said;

    /// <summary>Анимация объекта дошла до события.</summary>
    public void Say(Entity self, string name) => said.Add((self, name));

    private readonly System.Collections.Concurrent.ConcurrentQueue<MeshInstances> newInstances = new();

    internal void Show(MeshInstances instances) => newInstances.Enqueue(instances);

    /// <summary>Движок забирает новые списки копий.</summary>
    public void TakeInstances(Action<MeshInstances> use)
    {
        while (newInstances.TryDequeue(out var one)) use(one);
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<(EventCall? Call, Action? Listener)> happened = new();
    private readonly IReadOnlyDictionary<string, GameCall> calls;
    private const int MostCalls = 10_000;       // события зовут друг друга по кругу — лучше сказать об ошибке, чем зависнуть

    public void Call(EventCall call) => happened.Enqueue((call, null));

    /// <summary>Сразу позвать открытый метод компонента («Door.Open»), как событие. false — у объекта нет такого.</summary>
    public bool CallNow(Entity entity, string method, EventArgument argument)
    {
        if (entity.IsNull || !calls.TryGetValue(method, out var known)) return false;
        known.Run(entity, argument);
        return true;
    }

    /// <summary>Позвать у объекта метод method всех его компонентов, у кого он есть (OnTurnStart у логики и скриптов). В конце кадра.</summary>
    internal void CallAll(Entity entity, string method)
    {
        foreach (var call in calls.Values)
            if (call.Method == method)
                Call(new EventCall(new ObjectLink(entity), $"{call.Component}.{method}", default));
    }

    /// <summary>Кто какой интерфейс реализует (GameCode.Interfaces).</summary>
    internal IReadOnlyDictionary<string, List<(string Component, Func<Entity, bool> Has)>> Interfaces { get; } =
        new Dictionary<string, List<(string Component, Func<Entity, bool> Has)>>();

    internal void Call(Action listener) => happened.Enqueue((null, listener));

    /// <summary>Выполнить всё, что вызвали события за кадр. Вызов может вызвать новое событие.</summary>
    private void RunCalls()
    {
        for (int n = 0; happened.TryDequeue(out var one); n++)
        {
            var name = one.Call?.Method ?? "GameEvent";
            try
            {
                if (n >= MostCalls) throw new InvalidOperationException("events call each other endlessly");
                one.Listener?.Invoke();
                if (one.Call is not { } call) continue;
                if (!calls.TryGetValue(call.Method, out var known))
                    throw new MissingMethodException(call.Method);
                if (call.Object.Entity is { IsNull: false } entity) known.Run(entity, call.Argument);
                else if (call.Method == SetActiveCall) call.Object.SetActive(call.Argument.Bool);    // выключенный с начала объект ещё не создан — включить по номеру
                else if (call.Method == SelectCall) Pages?.Select(call.Object.Id);                  // элемент панели, которую только что включили
            }
            catch (Exception e)
            {
                Failed?.Invoke(name, e);
                if (n >= MostCalls) happened.Clear();
            }
        }
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<(string Id, bool On)> switches = new();

    /// <summary>Код игры включает или выключает объект.</summary>
    public event Action<string, bool>? ActiveAsked;

    /// <summary>Вызов события «включить или выключить объект», как SetActive в Unity: работает и с ещё не созданным объектом.</summary>
    public const string SetActiveCall = "GameObject.SetActive";

    /// <summary>Вызов события «выбрать элемент холста», как Selectable.Select в Unity: и у ещё не созданного объекта.</summary>
    public const string SelectCall = "Object.Select";

    internal void AskActive(string id, bool on)
    {
        asking[id] = on;
        switches.Enqueue((id, on));
    }

    /// <summary>
    /// О чём уже попросили SetActive в этом кадре, но ещё не сделали (сделается в конце кадра). Чтобы Active сразу
    /// отвечал новым, как activeSelf в Unity: SetActive(false) → Active == false (её 12.12: Branch по IsActive сразу после
    /// SetActive шёл наоборот). null — никто не просил.
    /// </summary>
    internal bool? Asked(string id) => asking.IsEmpty || id.Length == 0 ? null : asking.TryGetValue(id, out var on) ? on : null;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> asking = new();

    private void Switch()
    {
        while (switches.TryDequeue(out var order)) ActiveAsked?.Invoke(order.Id, order.On);
        asking.Clear();
    }

    internal void AskScene(SceneOrder order) => scenes.Enqueue(order);

    /// <summary>Этот объект переживёт смену сцены.</summary>
    internal void Keep(Entity entity)
    {
        if (!entity.IsNull && ids.TryGetValue(entity.Id, out var id)) kept[id] = 0;
    }

    /// <summary>Переживёт ли смену сцены: сам помечен или кто-то из его родителей.</summary>
    public bool IsKept(string? id)
    {
        for (int depth = 0; id is not null && depth < 1000; depth++)
        {
            if (kept.ContainsKey(id)) return true;
            id = shown.GetValueOrDefault(id)?.Parent;
        }
        return false;
    }

    /// <summary>Страницы интерфейса.</summary>
    public IUiPages? Pages { get; set; }

    /// <summary>Файлы .pgdata.</summary>
    public DataStore Data { get; }

    /// <summary>Копии префабов, которые ждут своей очереди.</summary>
    /// <summary>Графы своих видов (GraphLink): читаются из файлов проекта, как .pgdata.</summary>
    public GraphStore Graphs { get; }

    public PrefabCopies Copies { get; } = new();

    public LayerSet Layers { get; set; } = new([], []);

    public World(GameCode code)
    {
        readInput = code.ReadInput;
        calls = code.Calls;
        Interfaces = code.Interfaces;
        Data = new DataStore(code.DataTypes);
        Graphs = new GraphStore(path => Data.Read(path));
        known = [];
        foreach (var component in code.Components) known.TryAdd(component.Name, component);      // движок главнее, как и в «Свойствах»
        Store = new EntityStore { JobRunner = threads };
        life = new WorldLife((name, e) => Failed?.Invoke(name, e));
        Coroutines = new Coroutines((name, e) => Failed?.Invoke(name, e));
        var made = code.Systems.Select(create => create()).OrderBy(s => s.Order).ThenBy(s => s.Name, StringComparer.Ordinal).ToList();
        foreach (var system in made) system.Start(this);
        foreach (var system in made.OfType<ILifeSystem>()) life.Add(system);
        gizmos = [.. made.OfType<IGizmoSystem>()];
        systems = [.. made.Where(s => s is not ILifeSystem and not IGizmoSystem)];
    }

    public Entity? Find(string id) => entities.TryGetValue(id, out var entity) ? entity : null;

    /// <summary>Стена, земля, дом: то, что само не двигается.</summary>
    public bool IsStill(Entity entity) => RecordOf(entity) is { } r && !r.Components.ContainsKey("RigidBody") && !r.Components.ContainsKey("Rigidbody2D") && !r.Components.ContainsKey("Door") && !Characters.Bodies.Any(r.Components.ContainsKey);

    /// <summary>id объекта сцены; пусто — такого нет.</summary>
    public string IdOf(Entity entity) => entity.IsNull ? "" : ids.GetValueOrDefault(entity.Id, "");

    public string NameOf(Entity entity) => RecordOf(entity)?.Name ?? "";

    /// <summary>Убрать объект в конце кадра.</summary>
    public void Destroy(Entity entity) => doomed.Enqueue(entity);

    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> later = new();

    /// <summary>Сделать в конце кадра, когда системы отработали: добавить или убрать компонент (ObjectLink.Add, Remove).</summary>
    public void Later(Action change) => later.Enqueue(change);

    /// <summary>Поставить копию префаба в конце кадра.</summary>
    public void Spawn(SpawnOrder order) => spawns.Enqueue(order);

    private void SpawnAsked()
    {
        if (spawns.IsEmpty) return;
        asked.Clear();
        while (spawns.TryDequeue(out var order)) asked.Add(order);
        Spawning?.Invoke(asked);
    }

    /// <summary>На ком висит; пусто — ни на ком.</summary>
    public Entity ParentOf(Entity entity) => RecordOf(entity)?.Parent is { } id ? Find(id) ?? default : default;

    /// <summary>Место объекта в мире, с учётом всех родителей.</summary>
    public System.Numerics.Matrix4x4 PlaceOf(Entity entity)
    {
        var place = System.Numerics.Matrix4x4.Identity;
        for (int depth = 0; !entity.IsNull && depth < 64; depth++, entity = ParentOf(entity))
            if (entity.HasComponent<Transform>()) place *= entity.GetComponent<Transform>().Matrix;
        return place;
    }

    public string LayerOf(Entity entity) => RecordOf(entity)?.Layer ?? Layer.Usual;

    public IReadOnlyList<string> TagsOf(Entity entity) => RecordOf(entity)?.Tags ?? [];

    /// <summary>Объекты с меткой, в порядке списка объектов.</summary>
    public IReadOnlyList<ObjectLink> Tagged(string tag) =>
        shown.Where(r => r.Value.Tags.Contains(tag)).OrderBy(r => r.Value.Order).Select(r => new ObjectLink(r.Key)).Where(l => l.Exists).ToList();

    /// <summary>Объекты с таким именем, в порядке списка объектов.</summary>
    public IReadOnlyList<ObjectLink> Named(string name) =>
        shown.Where(r => r.Value.Name == name).OrderBy(r => r.Value.Order).Select(r => new ObjectLink(r.Key)).Where(l => l.Exists).ToList();

    internal EntityRecord? RecordOf(Entity entity) => !entity.IsNull && ids.TryGetValue(entity.Id, out var id) ? shown.GetValueOrDefault(id) : null;

    private void DestroyDoomed()
    {
        if (doomed.IsEmpty) return;
        gone.Clear();
        going.Clear();
        while (doomed.TryDequeue(out var entity))
            if (!entity.IsNull && ids.TryGetValue(entity.Id, out var id)) AddTree(id);
        if (gone.Count == 0) return;
        foreach (var id in gone) Put(id, null);
        Destroyed?.Invoke(gone);
        foreach (var id in gone) Copies.Return(id);
    }

    private void AddTree(string id)
    {
        if (!going.Add(id)) return;
        gone.Add(id);
        if (children.TryGetValue(id, out var own))
            foreach (var child in own) AddTree(child);
    }

    /// <summary>Запомнить, чей это ребёнок.</summary>
    private void Adopt(string id, string? before, string? now)
    {
        if (before == now) return;
        if (before is not null && children.TryGetValue(before, out var old)) old.Remove(id);
        if (now is null) return;
        if (!children.TryGetValue(now, out var own)) children[now] = own = [];
        own.Add(id);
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
    /// <summary>Вернуть объекту всё, как в сцене: редактор что-то показывал на нём (Timeline, клип).</summary>
    public void Reset(string id)
    {
        if (!shown.TryGetValue(id, out var record) || !entities.TryGetValue(id, out var entity) || entity.IsNull)
            return;
        foreach (var (name, values) in record.Pairs) PutComponent(entity, name, new ComponentReader(values));
    }

    /// <summary>Включить и выключить, о чём просили, не запуская систем: режим редактирования.</summary>
    public void ApplySwitches() => Switch();

    public void Put(string id, EntityRecord? record)
    {
        var old = shown.GetValueOrDefault(id);
        if (record is null || !record.Components.ContainsKey("Transform"))
        {
            if (entities.TryGetValue(id, out var leaving) && !leaving.IsNull)
            {
                life.Leave(leaving);                // OnDisable и OnDestroy — пока компоненты на месте
                Coroutines.Stop(leaving);
            }
            if (entities.Remove(id, out var gone) && !gone.IsNull)
            {
                Physics?.Remove(gone);
                Version++;
                ids.Remove(gone.Id);
                gone.DeleteEntity();
            }
            shown.Remove(id);
            Adopt(id, old?.Parent, null);
            return;
        }
        bool fresh = !entities.TryGetValue(id, out var entity);
        if (fresh)
        {
            entity = entities[id] = Store.CreateEntity();
            ids[entity.Id] = id;
            Version++;
            old = null;
        }
        if (entity.IsNull) return;          // игра сама удалила этот объект
        foreach (var (name, values) in record.Pairs)
            if (old is null || !old.Components.TryGetValue(name, out var before) || before.GetRawText() != values.GetRawText())
                PutComponent(entity, name, new ComponentReader(values));
        if (old is not null)
            foreach (var (name, _) in old.Pairs)
                if (!record.Components.ContainsKey(name) && known.TryGetValue(name, out var component))
                    component.Remove(entity);
        Adopt(id, shown.GetValueOrDefault(id)?.Parent, record.Parent);
        shown[id] = record;
        if (fresh) life.Born(entity);
    }

    /// <summary>Объект включили или выключили (SetActive): OnEnable или OnDisable; выключенный теряет корутины.</summary>
    public void Switched(Entity entity, bool on)
    {
        if (entity.IsNull) return;
        life.Switched(entity, on);
        if (!on) Coroutines.Stop(entity);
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

    /// <summary>Анимация меняет поле компонента из кода. false — такого компонента или поля нет.</summary>
    public bool SetField(Entity entity, string component, string field, System.Numerics.Vector3 value)
    {
        if (entity.IsNull || !known.TryGetValue(component, out var about) || about.Type.GetField(field) is not { } place)
            return false;
        object? changed = place.FieldType switch
        {
            var t when t == typeof(float) => value.X, var t when t == typeof(int) => (int)MathF.Round(value.X), var t when t == typeof(bool) => value.X > .5f,
            var t when t == typeof(System.Numerics.Vector3) => value, var t when t == typeof(System.Numerics.Vector2) => new System.Numerics.Vector2(value.X, value.Y), _ => null,
        };
        if (changed is null) return false;
        if (!writers.TryGetValue(about.Type, out var write))
            writers[about.Type] = write = typeof(World).GetMethod(nameof(Write), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(about.Type).CreateDelegate<Action<Entity, System.Reflection.FieldInfo, object>>();
        write(entity, place, changed);
        return true;
    }

    private static readonly Dictionary<Type, Action<Entity, System.Reflection.FieldInfo, object>> writers = [];

    private static void Write<T>(Entity entity, System.Reflection.FieldInfo field, object value) where T : struct, Friflo.Engine.ECS.IComponent
    {
        if (!entity.HasComponent<T>()) return;
        object box = entity.GetComponent<T>();
        field.SetValue(box, value);
        entity.GetComponent<T>() = (T)box;
    }

    /// <summary>Один кадр игры.</summary>
    private readonly List<ISystem> gizmos;

    /// <summary>
    /// OnDrawGizmos всех компонентов: подсказки в мире (Gizmos.DrawLine…). Зовёт редактор каждый кадр — и в игре, и в режиме
    /// редактирования, где остальной код игры стоит. Сломалась — убирается, как обычная система.
    /// </summary>
    /// <summary>Что выделено в редакторе (id объектов); в игре — ничего. По этому зовётся OnDrawGizmosSelected.</summary>
    public IReadOnlyCollection<string> Selected { get; set; } = [];

    /// <summary>Выделен ли объект или кто-то из его родителей.</summary>
    public bool IsSelected(Entity entity)
    {
        if (Selected.Count == 0) return false;
        for (int depth = 0; !entity.IsNull && depth < 64; depth++, entity = ParentOf(entity))
            if (Selected.Contains(IdOf(entity))) return true;
        return false;
    }

    public void DrawGizmos()
    {
        for (int i = 0; i < gizmos.Count; i++)
        {
            try
            {
                gizmos[i].Run();
            }
            catch (Exception e)
            {
                var broken = gizmos[i];
                gizmos.RemoveAt(i--);
                Failed?.Invoke(broken.Name, e);
            }
        }
    }

    /// <summary>unscaled — настоящее время кадра, без Time.Scale; не задано — то же, что delta.</summary>
    public void Step(float delta, float unscaled = -1)
    {
        Time.Delta = delta;
        Time.UnscaledDelta = unscaled < 0 ? delta : unscaled;
        Time.Total += delta;
        long start = Profiler.Start();
        Input.Update(Time.UnscaledDelta);
        readInput(Input);
        Profiler.End("input", start);
        life.Welcome();                         // новым объектам: Awake, OnEnable, Start — до их первого Update
        for (int i = 0; i < systems.Count; i++)
        {
            start = Profiler.Start();
            try
            {
                systems[i].Run();
                Profiler.End(systems[i].Name, start);
            }
            catch (Exception e)
            {
                var broken = systems[i];
                systems.RemoveAt(i--);
                Failed?.Invoke(broken.Name, e);
            }
        }
        start = Profiler.Start();
        Coroutines.Step(Time.Delta, Time.UnscaledDelta);
        LogicTrace.Flush(Time.UnscaledDelta);
        Profiler.End("coroutines", start);
        said.Clear();
        RunCalls();
        Switch();
        start = Profiler.Start();
        SpawnAsked();
        while (later.TryDequeue(out var change)) change();
        DestroyDoomed();
        Profiler.End("objects", start);
        while (scenes.TryDequeue(out var order)) SceneAsked?.Invoke(order);
        start = Profiler.Start();
        Physics?.Step(delta);
        Profiler.End("physics", start);
    }

    /// <summary>То же без мусора, для каждого кадра. Убранные объекты надо пропускать самим.</summary>
    public Dictionary<string, Entity>.Enumerator Walk() => entities.GetEnumerator();

    /// <summary>Обойти объекты сцены, которые ещё живы.</summary>
    public IEnumerable<(string Id, Entity Entity)> Entities()
    {
        foreach (var (id, entity) in entities)
            if (!entity.IsNull) yield return (id, entity);
    }

    public void Dispose()
    {
        foreach (var entity in entities.Values)          // игра кончилась: OnDisable и OnDestroy, как при удалении
            if (!entity.IsNull) life.Leave(entity);
        if (Current == this) Current = null;
        Physics?.Dispose();
        threads.Dispose();
    }
}
