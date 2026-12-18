using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG.Navigation.Flat;

/// <summary>
/// Водит всех NavAgent2D. Сетка и графы прыжков считаются в фоне; пока считаются, агенты стоят.
/// Агент с PlatformerMovement2D идёт по графу вида сбоку, с TopDownMovement2D — по сетке вида сверху.
/// Навигация только «жмёт кнопки» (NavAgent2D.Move и Jump), двигает сам герой — так же, как под игроком.
/// </summary>
public sealed partial class Navigator2D : INavigation2D, IDisposable
{
    /// <summary>Клетка сетки, метров.</summary>
    public const float CellSize = .25f;

    private const float Repath = .3f, FarGoal = .5f, StuckTime = 1f, Margin = 6f;

    private readonly World world;
    private readonly ArchetypeQuery<NavAgent2D, Transform> agents;
    private readonly ArchetypeQuery<NavObstacle, Transform> obstacles;
    private readonly Dictionary<int, Walk> walks = [];
    private readonly Dictionary<Jumper, Task<SideViewGraph>> graphs = [];
    private readonly List<(Vector2 At, float Radius, int Id)> crowd = [];
    private readonly System.Random random = new();
    private TopDownPlanner? planner;
    private Task<FlatGrid>? building;
    private CancellationTokenSource? stop;
    private int version;

    /// <summary>Путь одного агента и что он сейчас делает.</summary>
    private sealed class Walk
    {
        public readonly List<FlatStep> Steps = [];
        public readonly List<Vector2> Points = [];
        public int Now, Version = -1;
        public Vector3 PlannedFor;
        public float SinceRepath = float.MaxValue, Stuck, Flight;
        public bool InAir, Leaving;
        public Vector2 LastPlace;
    }

    public Navigator2D(World world)
    {
        this.world = world;
        agents = world.Store.Query<NavAgent2D, Transform>();
        obstacles = world.Store.Query<NavObstacle, Transform>();
    }

    public bool HasAgents => agents.Count > 0;

    public bool Ready => planner is not null;

    public FlatGrid? Grid => planner?.Grid;

    /// <summary>Посчитать сетку заново по твёрдому; пока считается, работает прежняя.</summary>
    public void Build(IReadOnlyList<FlatShape> shapes, Vector2 low, Vector2 high)
    {
        foreach (var agent in agents.Entities)
        {
            var at = agent.GetComponent<Transform>().Position;
            (low, high) = (Vector2.Min(low, new Vector2(at.X, at.Y)), Vector2.Max(high, new Vector2(at.X, at.Y)));
        }
        if (low.X > high.X) (low, high) = (Vector2.Zero, Vector2.Zero);
        stop?.Cancel();
        var mine = stop = new CancellationTokenSource();
        var (from, to) = (low - new Vector2(Margin), high + new Vector2(Margin));
        building = Task.Run(() => FlatGrid.Build(shapes, from, to, CellSize, mine.Token), mine.Token);
    }

    /// <summary>Дождаться сетки и графов прыжков, которые уже начали считаться: для проверок.</summary>
    public void Wait()
    {
        try { building?.Wait(); } catch (AggregateException) { }
        Take();
        try { Task.WaitAll([.. graphs.Values]); } catch (AggregateException) { }
    }

    public void Step(float delta)
    {
        Take();
        if (planner is null) return;
        Crowd();
        foreach (var entity in agents.Entities)
        {
            ref var agent = ref entity.GetComponent<NavAgent2D>();
            var walk = WalkOf(entity.Id);
            walk.SinceRepath += delta;
            Aim(ref agent, entity.GetComponent<Transform>().Position);
            (agent.Move, agent.Jump) = (Vector2.Zero, false);
            if (agent.IsStopped || !agent.HasGoal)
            {
                agent.HasPath = false;
                continue;
            }
            if (entity.HasComponent<PlatformerMovement2D>()) SideView(entity, ref agent, walk, delta);
            else if (entity.HasComponent<TopDownMovement2D>()) TopDown(entity, ref agent, walk, delta);
            if (agent.ShowPath) Draw(entity, walk);
        }
    }

    public Vector3? Nearest(Vector3 at, float radius, float reach) =>
        planner?.Nearest(new Vector2(at.X, at.Y), radius, reach) is { } place ? new Vector3(place, at.Z) : null;

    public bool Path(Vector3 from, Vector3 to, float radius, List<Vector3> into)
    {
        into.Clear();
        if (planner is null) return false;
        var points = new List<Vector2>();
        bool whole = planner.Path(new Vector2(from.X, from.Y), new Vector2(to.X, to.Y), radius, points);
        foreach (var point in points) into.Add(new Vector3(point, from.Z));
        return whole;
    }

    public Vector3? Random(Vector3 center, float radius, float agentRadius) =>
        planner?.Random(new Vector2(center.X, center.Y), radius, agentRadius, random) is { } place ? new Vector3(place, center.Z) : null;

    public void Dispose() => stop?.Cancel();

    /// <summary>Сетка досчиталась: старые пути и графы больше не годятся.</summary>
    private void Take()
    {
        if (building is not { IsCompleted: true } done) return;
        building = null;
        if (!done.IsCompletedSuccessfully) return;
        planner = new TopDownPlanner(done.Result);
        graphs.Clear();
        version++;
    }

    /// <summary>Граф для такого тела и прыжка; null — ещё считается.</summary>
    private SideViewGraph? GraphFor(Jumper who)
    {
        who = who.Rounded();
        if (!graphs.TryGetValue(who, out var task))
        {
            var grid = planner!.Grid;
            var token = stop?.Token ?? default;
            graphs[who] = task = Task.Run(() => SideViewGraph.Build(grid, who, token), token);
        }
        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    private Walk WalkOf(int id)
    {
        if (!walks.TryGetValue(id, out var walk)) walks[id] = walk = new Walk();
        return walk;
    }

    /// <summary>За кем идёт — туда и цель; дальше FollowRange — стоит.</summary>
    private static void Aim(ref NavAgent2D agent, Vector3 self)
    {
        if (!agent.Follow.Exists) return;
        var target = agent.Follow.Position;
        if (agent.FollowRange > 0 && Vector3.Distance(self, target) > agent.FollowRange)
        {
            agent.ResetPath();
            return;
        }
        agent.SetDestination(target);
    }

    private bool NeedsPath(in NavAgent2D agent, Walk walk) =>
        walk.Version != version || (agent.Asked && walk.Steps.Count == 0 && walk.Points.Count == 0)
        || (Vector3.Distance(walk.PlannedFor, agent.Destination) > FarGoal && walk.SinceRepath > Repath) || walk.Stuck > StuckTime;

    private void Planned(ref NavAgent2D agent, Walk walk)
    {
        (walk.Now, walk.Version, walk.PlannedFor, walk.SinceRepath, walk.Stuck, walk.InAir, walk.Leaving) = (0, version, agent.Destination, 0, 0, false, false);
        agent.Asked = false;
    }

    private void Draw(Entity entity, Walk walk)
    {
        var at = entity.GetComponent<Transform>().Position;
        var from = new Vector2(at.X, at.Y);
        if (entity.HasComponent<PlatformerMovement2D>())
            for (int index = walk.Now; index < walk.Steps.Count; index++)
            {
                var step = walk.Steps[index];
                var color = step.Kind switch { StepKind.Jump => Color.yellow, StepKind.Fall => Color.cyan, _ => Color.green };
                Debug.DrawLine(new Vector3(from, at.Z), new Vector3(step.Point, at.Z), color);
                from = step.Point;
            }
        else
            for (int index = walk.Now; index < walk.Points.Count; index++)
            {
                Debug.DrawLine(new Vector3(from, at.Z), new Vector3(walk.Points[index], at.Z), Color.green);
                from = walk.Points[index];
            }
    }
}
