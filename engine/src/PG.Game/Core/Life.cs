using Friflo.Engine.ECS;

namespace PG;

/// <summary>Когда движок зовёт метод компонента, кроме Update.</summary>
public enum LifeKind { Awake, OnEnable, Start, OnDisable, OnDestroy }

/// <summary>
/// Система для Awake, Start и других таких методов компонента. Её пишет генератор; зовётся не каждый кадр,
/// а когда объект появился, включился, выключился или исчезает. Чьи — в <see cref="World.Lives"/>.
/// </summary>
public interface ILifeSystem : ISystem
{
    LifeKind Kind { get; }
}

/// <summary>Система для OnDrawGizmos компонента. Её пишет генератор; зовётся каждый кадр и в режиме редактирования (<see cref="World.DrawGizmos"/>).</summary>
public interface IGizmoSystem : ISystem;

/// <summary>
/// Жизненный цикл объектов мира. Новые объекты копятся и в начале кадра получают Awake, потом OnEnable, потом Start —
/// так в Awake уже видны все объекты сцены. OnDisable и OnDestroy зовутся сразу, пока компоненты объекта ещё на месте.
/// </summary>
internal sealed class WorldLife(Action<string, Exception> failed)
{
    private readonly Dictionary<LifeKind, List<ILifeSystem>> systems = [];
    private readonly List<Entity> born = [], batch = [];
    private IReadOnlyList<Entity> now = [];
    private readonly List<(Entity Entity, Type Part)> added = [];

    /// <summary>Только у этого компонента: его добавили объекту посреди игры (ObjectLink.Add). null — у всех.</summary>
    public Type? For { get; private set; }

    /// <summary>Компонент добавили живому объекту: его Awake, OnEnable и Start — как в Unity у AddComponent; чужие не повторяются.</summary>
    public void Added(Entity entity, Type part)
    {
        if (systems.Count > 0) added.Add((entity, part));
    }

    /// <summary>Чьи методы зовутся сейчас.</summary>
    public IReadOnlyList<Entity> Now => now;

    public void Add(ILifeSystem system)
    {
        if (!systems.TryGetValue(system.Kind, out var list)) systems[system.Kind] = list = [];
        list.Add(system);
    }

    /// <summary>Объект появился в мире (сцена, копия префаба, включили выключенный в сцене).</summary>
    public void Born(Entity entity)
    {
        if (systems.Count > 0) born.Add(entity);
    }

    /// <summary>Начало кадра: всем новым — Awake, OnEnable, Start.</summary>
    public void Welcome()
    {
        foreach (var (entity, part) in added.ToArray())
        {
            if (entity.IsNull || born.Contains(entity)) continue;       // новый объект и так получит всё
            For = part;
            Run(LifeKind.Awake, [entity]);
            if (entity.Enabled) Run(LifeKind.OnEnable, [entity]);
            Run(LifeKind.Start, [entity]);
            For = null;
        }
        added.Clear();
        if (born.Count == 0) return;
        batch.Clear();
        foreach (var entity in born)
            if (!entity.IsNull) batch.Add(entity);
        born.Clear();
        Run(LifeKind.Awake, batch);
        Run(LifeKind.OnEnable, batch.Where(e => !e.IsNull && e.Enabled).ToList());
        Run(LifeKind.Start, batch.Where(e => !e.IsNull).ToList());
    }

    /// <summary>Объект включили или выключили (SetActive).</summary>
    public void Switched(Entity entity, bool on)
    {
        if (born.Contains(entity)) return;              // ещё не начинал: OnEnable получит вместе с Awake
        One(on ? LifeKind.OnEnable : LifeKind.OnDisable, entity);
    }

    /// <summary>Объект сейчас исчезнет: удалили, ушла сцена, кончилась игра.</summary>
    public void Leave(Entity entity)
    {
        if (born.Remove(entity) || entity.IsNull) return;         // не успел начаться — и заканчивать нечего
        if (entity.Enabled) One(LifeKind.OnDisable, entity);
        One(LifeKind.OnDestroy, entity);
    }

    private void One(LifeKind kind, Entity entity)
    {
        if (systems.ContainsKey(kind)) Run(kind, [entity]);
    }

    private void Run(LifeKind kind, IReadOnlyList<Entity> who)
    {
        if (who.Count == 0 || !systems.TryGetValue(kind, out var list)) return;
        var before = now;
        now = who;
        foreach (var system in list)
        {
            try
            {
                system.Run();
            }
            catch (Exception e)
            {
                failed(system.Name, e);         // один упавший Start не мешает остальным
            }
        }
        now = before;
    }
}
