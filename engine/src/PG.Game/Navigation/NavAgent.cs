using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>
/// Сам обходит стены и других. Без кода: выбери, за кем идти (Follow). Из кода: <c>ref NavAgent agent</c>, затем <c>agent.SetDestination(место)</c>.
/// </summary>
public struct NavAgent : IComponent
{
    public float Speed, Acceleration;

    /// <summary>За сколько секунд поворачивается туда, куда идёт.</summary>
    public float TurnTime;

    /// <summary>Остановиться, не доходя столько метров.</summary>
    public float StoppingDistance;

    /// <summary>Сколько места ему нужно, чтобы разойтись с другими.</summary>
    public float Radius;

    /// <summary>Обходить других.</summary>
    public bool Avoid;

    /// <summary>За кем идти.</summary>
    public ObjectLink Follow;

    /// <summary>Follow замечает дальше этого — не идёт. 0 — видит всегда.</summary>
    public float FollowRange;

    /// <summary>Поворачивать ли его самого.</summary>
    public bool Rotate;

    // --- что происходит сейчас -------------------------------------------------------------------
    public Vector3 Velocity { get; internal set; }

    /// <summary>Идёт: путь есть и ещё не пройден.</summary>
    public bool HasPath { get; internal set; }

    /// <summary>Дошёл. Или стоит и никуда не собирался.</summary>
    public readonly bool Arrived => !HasPath && !Asked;

    /// <summary>Сколько метров осталось по пути.</summary>
    public float RemainingDistance { get; internal set; }

    /// <summary>До места дойти нельзя, идёт как можно ближе.</summary>
    public bool Partial { get; internal set; }

    /// <summary>Стоит там, где можно ходить.</summary>
    public bool IsOnNavMesh { get; internal set; }

    /// <summary>Замер: путь помнит, но не идёт.</summary>
    public bool IsStopped { get; set; }

    public Vector3 Destination { get; private set; }

    internal bool Asked, HasGoal;
    internal float Wait, TurnSpeed;

    /// <summary>Идти сюда. Можно звать каждый кадр: путь пересчитается, только если место заметно изменилось.</summary>
    public void SetDestination(Vector3 to)
    {
        if (HasGoal && Vector3.DistanceSquared(to, Destination) < .04f) return;
        (Destination, HasGoal, Asked) = (to, true, true);
    }

    /// <summary>Больше никуда не идти.</summary>
    public void ResetPath() => (HasGoal, Asked, HasPath) = (false, false, false);

    internal void Read(ComponentReader c)
    {
        Speed = Math.Max(0, c.Float("Speed", 3.5f));
        Acceleration = Math.Max(.1f, c.Float("Acceleration", 12));
        TurnTime = c.Float("TurnTime", .15f);
        StoppingDistance = Math.Max(0, c.Float("StoppingDistance", .5f));
        Radius = Math.Max(.05f, c.Float("Radius", .5f));
        Avoid = c.Bool("Avoid", true);
        Follow = new ObjectLink(c.Text("Follow", ""));
        FollowRange = c.Float("FollowRange", 0);
        Rotate = c.Bool("Rotate", true);
    }
}

/// <summary>Круглое препятствие, которое обходят: костёр, ящик. Может двигаться.</summary>
[AddComponentMenu("hero")]
public struct NavObstacle : IComponent
{
    [Default(1f)]
    [Min(0.05f)]
    [Max(100f)]
    public float Radius;

    internal static NavObstacle Read(ComponentReader c) => new() { Radius = Math.Max(.05f, c.Float("Radius", 1)) };
}

public static class NavComponents
{
    public static void AddTo(GameCode code)
    {
        code.Add(new GameComponent(nameof(NavAgent), typeof(NavAgent), (entity, values) =>
        {
            var agent = entity.HasComponent<NavAgent>() ? entity.GetComponent<NavAgent>() : default;        // поправили скорость — путь не сбивается
            agent.Read(values);
            entity.AddComponent(agent);
            if (!entity.HasComponent<CharacterBody>())
                entity.AddComponent(new CharacterBody { Feet = -.5f, Height = 1, Radius = .25f });
        }, entity => entity.RemoveComponent<NavAgent>()));
        code.AddComponent(nameof(NavObstacle), NavObstacle.Read);
        code.AddCall(nameof(NavAgent), "ResetPath", "", (entity, _) =>
        {
            if (entity.HasComponent<NavAgent>()) entity.GetComponent<NavAgent>().ResetPath();
        });
    }
}
