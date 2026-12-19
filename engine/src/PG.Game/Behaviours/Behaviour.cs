using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>
/// ИИ объекта: играет граф «Поведение» (.pgbehavior). Без кода: положи файл в Brain и героиню в Target.
/// Ходит через NavAgent (он добавляется сам). Из кода: <c>behaviour.State</c> — имя текущего состояния,
/// <c>behaviour.Send("Позвали")</c> — событие для перехода «Событие». Справка — docs/AI.md.
/// </summary>
[AddComponentMenu("hero")]
public struct Behaviour : IComponent
{
    /// <summary>Файл «Поведения».</summary>
    public GraphLink<BehaviourGraph> Brain;

    /// <summary>Цель: кого видеть, за кем идти, от кого убегать (обычно героиня).</summary>
    public ObjectLink Target;

    /// <summary>Видит не дальше стольких метров.</summary>
    [Default(12f)]
    [Min(0f)]
    [Max(1000f)]
    public float SightRange;

    /// <summary>Ширина поля зрения, в градусах: 360 — видит и спиной.</summary>
    [Default(120f)]
    [Min(0f)]
    [Max(360f)]
    public float SightAngle;

    /// <summary>Стены закрывают цель: за стеной не видит.</summary>
    [Default(true)]
    public bool WallsBlock;

    // --- что происходит сейчас -------------------------------------------------------------------

    /// <summary>Имя текущего состояния (поле Name узла; пусто — ещё не начал или в графе нет состояний).</summary>
    public readonly string State => Current?.Name ?? "";

    /// <summary>id узла текущего состояния в файле «Поведения»: его подсвечивает окно графа во время игры.</summary>
    public readonly string StateNode => Current?.Id ?? "";

    /// <summary>Сколько секунд в текущем состоянии.</summary>
    public readonly float TimeInState => World.Current is { } world ? world.Time.Total - Entered : 0;

    /// <summary>Событие для переходов «Событие»: проверится в этом кадре.</summary>
    public readonly void Send(string name) => Events?.Add(name);

    internal BehaviourGraph.State? Current;
    internal BehaviourGraph? Graph;
    internal HashSet<string>? Events;
    internal float Entered, Rest, BaseSpeed;
    internal Vector3 Home;
    internal bool Started;

    internal void Read(ComponentReader c)
    {
        Brain = new GraphLink<BehaviourGraph>(c.Text("Brain", ""));
        Target = new ObjectLink(c.Text("Target", ""));
        SightRange = Math.Max(0, c.Float("SightRange", 12));
        SightAngle = Math.Clamp(c.Float("SightAngle", 120), 0, 360);
        WallsBlock = c.Bool("WallsBlock", true);
        Events ??= [];
    }
}

public static class BehaviourComponents
{
    public static void AddTo(GameCode code)
    {
        code.AddGraphKind<BehaviourGraph>();
        code.Add(new GameComponent(nameof(Behaviour), typeof(Behaviour), (entity, values) =>
        {
            var behaviour = entity.HasComponent<Behaviour>() ? entity.GetComponent<Behaviour>() : default;     // поправили поле — состояние не сбивается
            behaviour.Read(values);
            entity.AddComponent(behaviour);
            if (!entity.HasComponent<NavAgent>())
            {
                var agent = new NavAgent();
                agent.Read(new ComponentReader(default));
                entity.AddComponent(agent);
                if (!entity.HasComponent<CharacterBody>())
                    entity.AddComponent(new CharacterBody { Feet = -.5f, Height = 1, Radius = .25f });
            }
        }, entity => entity.RemoveComponent<Behaviour>()));
        code.AddSystem<BehaviourSystem>();
    }
}
