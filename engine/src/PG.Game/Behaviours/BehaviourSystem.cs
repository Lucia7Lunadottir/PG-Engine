using System.Numerics;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>
/// Каждый кадр ведёт объекты с <see cref="Behaviour"/> по их «Поведению»: проверяет переходы текущего состояния
/// (сверху вниз, первый сработавший уводит) и делает дело состояния через NavAgent. Работает раньше навигации:
/// куда идти, навигация узнаёт в том же кадре.
/// </summary>
public sealed class BehaviourSystem : ISystem
{
    private const float Pause = 2;              // бродит: столько секунд стоит, дойдя до места
    private const float Eye = .8f;              // глаза — на столько выше места объекта и цели: луч не цепляет землю
    private const float TurnSpeed = 6;          // смотрит на цель: как быстро поворачивается

    private World world = null!;
    private ArchetypeQuery<Transform, Behaviour> thinkers = null!;

    public string Name => nameof(BehaviourSystem);

    public int Order => 940;

    public void Start(World w)
    {
        world = w;
        thinkers = w.Store.Query<Transform, Behaviour>();
    }

    public void Run()
    {
        if (world.Time.Delta <= 0) return;
        foreach (var entity in thinkers.Entities)
        {
            if (!entity.Enabled) continue;
            ref var behaviour = ref entity.GetComponent<Behaviour>();
            if (!behaviour.Brain.Exists) continue;
            Think(entity, ref behaviour);
            behaviour.Events?.Clear();
        }
    }

    private void Think(Entity entity, ref Behaviour behaviour)
    {
        var graph = behaviour.Brain.Value;
        if (!behaviour.Started || behaviour.Graph != graph)          // первый кадр или файл перечитали
        {
            Begin(entity, ref behaviour, graph);
            return;
        }
        if (behaviour.Current is not { } state) return;
        foreach (var transition in Exits(state))
        {
            if (!Holds(entity, ref behaviour, transition)) continue;
            if (transition.Follow(nameof(BehaviourGraph.Transition.To)) is BehaviourGraph.State next)
            {
                Enter(entity, ref behaviour, next);
                break;
            }
        }
        Act(entity, ref behaviour);
    }

    private void Begin(Entity entity, ref Behaviour behaviour, BehaviourGraph graph)
    {
        behaviour.Graph = graph;
        behaviour.Started = true;
        behaviour.Events ??= [];
        behaviour.Home = entity.GetComponent<Transform>().Position;
        if (entity.HasComponent<NavAgent>()) behaviour.BaseSpeed = entity.GetComponent<NavAgent>().Speed;
        behaviour.Current = null;
        var first = graph.First<BehaviourGraph.Start>()?.Follow(nameof(BehaviourGraph.Start.Next)) as BehaviourGraph.State
                    ?? graph.First<BehaviourGraph.State>();
        if (first is not null) Enter(entity, ref behaviour, first);
    }

    /// <summary>Переходы состояния сверху вниз: так видно на поле, какой проверяется первым.</summary>
    private static IEnumerable<BehaviourGraph.Transition> Exits(BehaviourGraph.State state) =>
        state.FollowAll(nameof(BehaviourGraph.State.Exits)).OfType<BehaviourGraph.Transition>()
             .OrderBy(transition => transition.Place.Y).ThenBy(transition => transition.Place.X);

    private void Enter(Entity entity, ref Behaviour behaviour, BehaviourGraph.State state)
    {
        if (behaviour.Current is { OnExit.Length: > 0 } left) world.CallAll(entity, left.OnExit);
        behaviour.Current = state;
        behaviour.Entered = world.Time.Total;
        behaviour.Rest = 0;
        if (entity.HasComponent<NavAgent>())
        {
            ref var agent = ref entity.GetComponent<NavAgent>();
            agent.Speed = state.Speed > 0 ? state.Speed : behaviour.BaseSpeed;
            agent.ResetPath();
        }
        if (state.Parameter.Length > 0 && entity.HasComponent<Animator>())
            entity.GetComponent<Animator>().SetFloat(state.Parameter, state.Value);
        if (state.OnEnter.Length > 0) world.CallAll(entity, state.OnEnter);
        if (state.Do == BehaviourAction.Talk) Dialogues.Start(new ObjectLink(entity));      // его Talk: диалог и героиня
    }

    // --- условия -----------------------------------------------------------------------------------

    private bool Holds(Entity entity, ref Behaviour behaviour, BehaviourGraph.Transition transition)
    {
        bool holds = transition.When switch
        {
            BehaviourCondition.Always => true,
            BehaviourCondition.AfterSeconds => world.Time.Total - behaviour.Entered >= transition.Seconds,
            BehaviourCondition.SeesTarget => Sees(entity, behaviour),
            BehaviourCondition.TargetNear => behaviour.Target.Exists && Vector3.Distance(Place(entity), behaviour.Target.Position) <= transition.Distance,
            BehaviourCondition.Arrived => !entity.HasComponent<NavAgent>() || entity.GetComponent<NavAgent>().Arrived,
            BehaviourCondition.Event => behaviour.Events?.Contains(transition.Event) == true,
            BehaviourCondition.Talking => Dialogues.IsOpen && Dialogues.With.Entity == entity,
            _ => false,
        };
        return holds != transition.Not;
    }

    /// <summary>Цель не дальше SightRange, в поле зрения и (если стены закрывают) луч до неё не упёрся в другое.</summary>
    internal static bool Sees(Entity entity, in Behaviour behaviour)
    {
        if (!behaviour.Target.Exists) return false;
        var place = entity.GetComponent<Transform>();
        var eye = place.Position + Vector3.UnitY * Eye;
        var goal = behaviour.Target.Position + Vector3.UnitY * Eye;
        var way = goal - eye;
        float distance = way.Length();
        if (distance > behaviour.SightRange) return false;
        if (distance < 1e-3f) return true;
        var flat = new Vector3(way.X, 0, way.Z);
        var forward = place.Forward;
        forward.Y = 0;
        if (behaviour.SightAngle < 360 && flat.LengthSquared() > 1e-6f && forward.LengthSquared() > 1e-6f)
        {
            float cosine = Vector3.Dot(Vector3.Normalize(flat), Vector3.Normalize(forward));
            if (cosine < MathF.Cos(behaviour.SightAngle * .5f * MathF.PI / 180)) return false;
        }
        if (!behaviour.WallsBlock) return true;
        if (!Physics.Raycast(eye, way / distance, out var hit, distance, new ObjectLink(entity))) return true;
        return hit.Object.Entity == behaviour.Target.Entity || hit.Distance >= distance - .5f;       // упёрся в саму цель или совсем рядом с ней
    }

    // --- дела --------------------------------------------------------------------------------------

    private void Act(Entity entity, ref Behaviour behaviour)
    {
        if (behaviour.Current is not { } state || !entity.HasComponent<NavAgent>()) return;
        ref var agent = ref entity.GetComponent<NavAgent>();
        var target = behaviour.Target;
        switch (state.Do)
        {
            case BehaviourAction.Stand:
                break;
            case BehaviourAction.Wander:
                Wander(ref behaviour, ref agent, state.Radius);
                break;
            case BehaviourAction.Follow:
                if (target.Exists) agent.SetDestination(target.Position);
                break;
            case BehaviourAction.Flee:
                if (target.Exists) agent.SetDestination(Away(Place(entity), target.Position, state.Radius));
                break;
            case BehaviourAction.GoHome:
                agent.SetDestination(behaviour.Home);
                break;
            case BehaviourAction.LookAt:
            case BehaviourAction.Talk:
                if (target.Exists) Turn(ref entity.GetComponent<Transform>(), target.Position, world.Time.Delta);
                break;
        }
    }

    private void Wander(ref Behaviour behaviour, ref NavAgent agent, float radius)
    {
        if (!agent.Arrived) return;
        behaviour.Rest += world.Time.Delta;
        if (behaviour.Rest < Pause && world.Time.Total - behaviour.Entered > Pause) return;      // дошёл — постоять; в начале — сразу в путь
        behaviour.Rest = 0;
        if (Nav.Random(behaviour.Home, radius) is { } walk) agent.SetDestination(walk);
    }

    /// <summary>Место на radius метров дальше от цели, на земле, где можно ходить.</summary>
    private static Vector3 Away(Vector3 from, Vector3 danger, float radius)
    {
        var way = from - danger;
        way.Y = 0;
        if (way.LengthSquared() < 1e-6f) way = Vector3.UnitX;
        var goal = from + Vector3.Normalize(way) * radius;
        return Nav.Nearest(goal, radius) ?? goal;
    }

    private static void Turn(ref Transform place, Vector3 to, float delta)
    {
        var way = to - place.Position;
        if (way.X * way.X + way.Z * way.Z < 1e-6f) return;
        var wanted = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-way.X, -way.Z));       // вперёд — это −Z
        place.Rotation = Quaternion.Slerp(place.Rotation, wanted, Math.Min(1, TurnSpeed * delta));
    }

    private static Vector3 Place(Entity entity) => entity.GetComponent<Transform>().Position;
}
