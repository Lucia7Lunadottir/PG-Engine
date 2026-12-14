using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Navigation;

/// <summary>
/// Водит всех NavAgent. Карта считается в фоне. Пути и шаги считаются на нескольких ядрах: потоки только читают карту и пишут каждый в своё место.
/// </summary>
public sealed class Navigator : INavigation, IDisposable
{
    private const int Portion = 16, PathsAtOnce = 6;
    private const double PathTime = 1.5;        // столько миллисекунд на кадр можно искать пути; кому не хватило — в следующем
    private const float Repath = .35f, FarGoal = .6f, Squeeze = 1.6f;

    private struct Walker
    {
        public Entity Entity;
        public NavAgent Agent;
        public CharacterBody Body;
        public Vector3 Feet, Next;
        public bool Moves, Lost;
        public Way Way;
    }

    /// <summary>Путь одного агента: точки и на какой он сейчас.</summary>
    private sealed class Way
    {
        public readonly List<Vector3> Points = [];
        public int Now;
        public bool Whole;
        public int Seen;
    }

    private readonly World world;
    private readonly ArchetypeQuery<NavAgent, Transform> agents;
    private readonly ArchetypeQuery<NavObstacle, Transform> obstacles;
    private readonly Dictionary<int, Way> ways = [];
    private readonly Dictionary<(int, int), List<int>> cells = [];
    private readonly Stack<List<int>> spare = new();
    private readonly List<(Vector3 At, float Radius)> things = [];
    private readonly System.Random random = new();
    private Walker[] walkers = [];
    private int count, frame;
    private NavMap? map;
    private Task<NavMap?>? building;
    private CancellationTokenSource? stop;
    private float cell = 2;

    public Navigator(World world)
    {
        this.world = world;
        agents = world.Store.Query<NavAgent, Transform>();
        obstacles = world.Store.Query<NavObstacle, Transform>();
    }

    public bool Ready => map is not null;

    public bool HasAgents => agents.Count > 0;

    public NavMap? Map => map;

    /// <summary>Построить карту заново; пока строится, работает прежняя.</summary>
    public void Build(NavGeometry geometry, NavSettings settings)
    {
        stop?.Cancel();
        var mine = stop = new CancellationTokenSource();
        building = Task.Run(() => NavMap.Build(geometry, settings, Jobs.Threads, mine.Token), mine.Token);
    }

    /// <summary>Взять готовую (запечённую) карту: строить не нужно.</summary>
    public void Use(NavMap baked)
    {
        stop?.Cancel();
        (building, map) = (null, baked);
    }

    /// <summary>Дождаться карты: для проверок.</summary>
    public void Wait()
    {
        building?.Wait();
        Take();
    }

    private void Take()
    {
        if (building is not { IsCompleted: true } done) return;
        building = null;
        if (done.IsCompletedSuccessfully) map = done.Result;
        else if (done.Exception is { } e && done.IsFaulted)
            Console.Error.WriteLine($"navigation: {e.InnerException?.Message}");
    }

    // --- кадр ------------------------------------------------------------------------------------------------
    public void Step(float delta)
    {
        Take();
        if (map is not { } now || delta <= 0 || agents.Count == 0) return;
        frame++;
        Collect(delta);
        Plan(now);
        Crowd();
        Jobs.For(count, i => Walk(ref walkers[i], i, now, delta), Portion);
        for (int i = 0; i < count; i++) Apply(ref walkers[i], delta);
        Forget();
    }

    private void Collect(float delta)
    {
        count = 0;
        float widest = .5f;
        foreach (var entity in agents.Entities)
        {
            if (count == walkers.Length) Array.Resize(ref walkers, Math.Max(16, count * 2));
            ref var w = ref walkers[count++];
            w = new Walker { Entity = entity, Agent = entity.GetComponent<NavAgent>(), Body = entity.HasComponent<CharacterBody>() ? entity.GetComponent<CharacterBody>() : default };
            w.Feet = entity.GetComponent<Transform>().Position + Vector3.UnitY * w.Body.Feet;
            if (!ways.TryGetValue(entity.Id, out var way)) ways[entity.Id] = way = new Way();
            way.Seen = frame;
            w.Way = way;
            w.Agent.Wait -= delta;
            widest = Math.Max(widest, w.Agent.Radius);
            Chase(ref w.Agent, w.Feet);
        }
        cell = widest * 2 * Squeeze;
        things.Clear();
        foreach (var entity in obstacles.Entities)
        {
            things.Add((entity.GetComponent<Transform>().Position, entity.GetComponent<NavObstacle>().Radius));
            cell = Math.Max(cell, entity.GetComponent<NavObstacle>().Radius + widest);
        }
    }

    /// <summary>Идёт за кем-то: цель сдвинулась — путь надо обновить.</summary>
    private static void Chase(ref NavAgent a, Vector3 feet)
    {
        if (!a.Follow.Exists) return;
        var target = a.Follow.Position;
        if (a.FollowRange > 0 && Vector3.Distance(target, feet) > a.FollowRange)
        {
            if (a.HasGoal) a.ResetPath();
            return;
        }
        if (a.HasGoal && Vector3.Distance(target, a.Destination) < FarGoal && (a.HasPath || Vector3.Distance(feet, target) <= a.StoppingDistance + FarGoal))
            return;
        if (a.HasGoal && a.Wait > 0) return;
        a.SetDestination(target);
    }

    private readonly List<int> wanting = [];

    private void Plan(NavMap now)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        wanting.Clear();
        // очередь идёт по кругу: каждый раз начинаем с того, на ком остановились
        for (int i = 0; i < count; i++)
            if (walkers[(i + turn) % count].Agent is { Asked: true, Wait: <= 0 })
                wanting.Add((i + turn) % count);
        for (int done = 0; done < wanting.Count; done += PathsAtOnce)
        {
            turn = wanting[done];
            if (done > 0 && System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds > PathTime)
                return;
            Find(now, done, Math.Min(PathsAtOnce, wanting.Count - done));
        }
    }

    private int turn;

    private void Find(NavMap now, int first, int many) => Jobs.For(many, n =>
    {
        ref var w = ref walkers[wanting[first + n]];
        w.Way.Whole = now.Path(w.Feet, w.Agent.Destination, w.Way.Points);
        w.Way.Now = w.Way.Points.Count > 1 ? 1 : 0;
        w.Agent.HasPath = w.Way.Points.Count > 0;
        w.Agent.Partial = !w.Way.Whole;
        w.Agent.Asked = false;
        // далеко до цели — новый путь нужен реже: за полсекунды она всё равно почти не сдвинется
        w.Agent.Wait = Repath * (1 + Math.Min(4, Vector3.Distance(w.Feet, w.Agent.Destination) / 25));
    }, 1);

    /// <summary>Кто рядом с кем: агенты по клеткам.</summary>
    private void Crowd()
    {
        foreach (var list in cells.Values)
        {
            list.Clear();
            spare.Push(list);
        }
        cells.Clear();
        for (int i = 0; i < count; i++) Put(walkers[i].Feet, i);
        for (int i = 0; i < things.Count; i++) Put(things[i].At, -1 - i);
    }

    private void Put(Vector3 at, int who)
    {
        var key = ((int)MathF.Floor(at.X / cell), (int)MathF.Floor(at.Z / cell));
        if (!cells.TryGetValue(key, out var list)) cells[key] = list = spare.Count > 0 ? spare.Pop() : [];
        list.Add(who);
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0 };

    /// <summary>Один шаг. Зовётся из нескольких потоков: меняет только w.</summary>
    private void Walk(ref Walker w, int self, NavMap now, float delta)
    {
        ref var a = ref w.Agent;
        var wish = a is { HasPath: true, IsStopped: false } ? Along(ref w) : Vector3.Zero;
        bool goes = wish != Vector3.Zero;
        if (a.Avoid) wish += Aside(w, self, wish);
        if (wish.Length() > a.Speed && a.Speed > 0) wish = Vector3.Normalize(wish) * a.Speed;
        var way = wish - Flat(a.Velocity);
        float step = a.Acceleration * delta, length = way.Length();
        var velocity = length <= step ? wish : Flat(a.Velocity) + way / length * step;
        w.Moves = goes || velocity.LengthSquared() > 1e-4f;
        if (!w.Moves)
        {
            a.Velocity = default;
            a.IsOnNavMesh |= now.Nearest(w.Feet, 1) is not null;
            return;
        }
        if (now.Slide(w.Feet, w.Feet + velocity * delta) is not { } next)
        {
            (w.Lost, a.Velocity, a.IsOnNavMesh) = (true, default, false);
            return;
        }
        a.IsOnNavMesh = true;
        a.Velocity = Flat(next - w.Feet) / delta;
        w.Next = next;
    }

    /// <summary>К следующему повороту пути.</summary>
    private static Vector3 Along(ref Walker w)
    {
        ref var a = ref w.Agent;
        var (points, feet) = (w.Way.Points, w.Feet);
        while (w.Way.Now < points.Count - 1 && Flat(points[w.Way.Now] - feet).Length() < Math.Max(.25f, a.Radius * .8f))
            w.Way.Now++;
        var way = Flat(points[w.Way.Now] - feet);
        float left = way.Length(), near = left;
        for (int i = w.Way.Now + 1; i < points.Count; i++) left += Vector3.Distance(points[i - 1], points[i]);
        a.RemainingDistance = left;
        if (left <= Math.Max(.12f, a.StoppingDistance))
        {
            a.HasPath = false;
            return Vector3.Zero;
        }
        // перед концом притормаживает, чтобы не проскочить
        float speed = Math.Min(a.Speed, MathF.Sqrt(2 * a.Acceleration * Math.Max(.01f, left - a.StoppingDistance)));
        return near > 1e-3f ? way / near * speed : Vector3.Zero;
    }

    /// <summary>Разойтись с соседями: от близких — в сторону, встречных — обойти справа.</summary>
    private Vector3 Aside(in Walker w, int self, Vector3 wish)
    {
        var result = Vector3.Zero;
        var ahead = wish.LengthSquared() > 1e-4f ? Vector3.Normalize(wish) : Vector3.Zero;
        int cx = (int)MathF.Floor(w.Feet.X / cell), cz = (int)MathF.Floor(w.Feet.Z / cell);
        for (int x = cx - 1; x <= cx + 1; x++)
            for (int z = cz - 1; z <= cz + 1; z++)
            {
                if (!cells.TryGetValue((x, z), out var list)) continue;
                foreach (int other in list)
                {
                    if (other == self) continue;
                    var (at, radius) = other >= 0 ? (walkers[other].Feet, walkers[other].Agent.Radius) : things[-1 - other];
                    if (MathF.Abs(at.Y - w.Feet.Y) > 2) continue;
                    var from = Flat(w.Feet - at);
                    float close = w.Agent.Radius + radius, far = close * Squeeze, distance = from.Length();
                    if (distance >= far) continue;
                    // стоят в одной точке: расходятся каждый в свою сторону
                    var push = distance > 1e-3f ? from / distance : new Vector3(MathF.Cos(self * 2.4f), 0, MathF.Sin(self * 2.4f));
                    float power = (far - distance) / (far - close * .5f);
                    result += push * power * w.Agent.Speed * (distance < close ? 1.6f : .5f);
                    float facing = Vector3.Dot(ahead, -push);
                    if (facing > .3f)
                        result += new Vector3(-ahead.Z, 0, ahead.X) * (facing * power * w.Agent.Speed * .8f);
                }
            }
        return result;
    }

    private const float Look = .7f;

    /// <summary>Карта знает высоту с точностью до клетки; точнее скажет физика.</summary>
    private float Ground(in Walker w)
    {
        if (world.Physics?.Sweep(w.Entity, w.Next + Vector3.UnitY * Look, -2 * Look * Vector3.UnitY, 0) is not { } hit || hit.Entity.IsNull || !world.IsStill(hit.Entity))
            return w.Next.Y;
        return hit.Point.Y;
    }

    private void Apply(ref Walker w, float delta)
    {
        ref var t = ref w.Entity.GetComponent<Transform>();
        if (w.Moves && !w.Lost) t.Position = w.Next with { Y = Ground(w) - w.Body.Feet };
        var flat = Flat(w.Agent.Velocity);
        if (w.Agent.Rotate && w.Agent.HasPath && flat.LengthSquared() > .04f)
            t.Rotation = w.Body.Face(Angles.SmoothDamp(w.Body.Facing(t), Angles.Yaw(flat), ref w.Agent.TurnSpeed, w.Agent.TurnTime, delta));
        w.Entity.GetComponent<NavAgent>() = w.Agent;
    }

    private void Forget()
    {
        if (ways.Count <= count + 64) return;
        foreach (var id in ways.Where(p => p.Value.Seen != frame).Select(p => p.Key).ToList())
            ways.Remove(id);
    }

    // --- вопросы из кода ------------------------------------------------------------------------------------------
    public Vector3? Nearest(Vector3 at, float reach) => map?.Nearest(at, reach)?.At;

    public bool Path(Vector3 from, Vector3 to, List<Vector3> into) => map?.Path(from, to, into) ?? false;

    public Vector3? Random(Vector3 center, float radius)
    {
        lock (random) return map?.Random(center, radius, random);
    }

    public Vector3? Blocked(Vector3 from, Vector3 to) => map?.Blocked(from, to);

    public void Dispose() => stop?.Cancel();
}
