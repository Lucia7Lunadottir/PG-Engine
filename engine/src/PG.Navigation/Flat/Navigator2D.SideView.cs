using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG.Navigation.Flat;

/// <summary>Агент вида сбоку: идёт по графу шагами — пешком, прыжком, падением, — нажимая бег и прыжок героя.</summary>
public sealed partial class Navigator2D
{
    private void SideView(Entity entity, ref NavAgent2D agent, Walk walk, float delta)
    {
        ref readonly var place = ref entity.GetComponent<Transform>();
        ref readonly var mover = ref entity.GetComponent<PlatformerMovement2D>();
        var body = Body2D.Of(world, entity);
        var feet = body.Feet(place);
        var who = new Jumper(body.Half.X * 2, body.Half.Y * 2, mover.JumpHeight, mover.Speed, Body2D.Earth * Math.Max(body.GravityScale, .01f));
        if (GraphFor(who) is not { } graph) return;
        if (mover.IsGrounded && !walk.InAir && NeedsPath(agent, walk))
        {
            var goal = new Vector2(agent.Destination.X, agent.Destination.Y - (agent.Follow.Exists ? Body2D.Of(world, agent.Follow.Entity).Half.Y : 0));
            agent.Partial = !graph.Path(feet, goal, walk.Steps);
            Planned(ref agent, walk);
        }
        var destination = new Vector2(agent.Destination.X, agent.Destination.Y);
        bool close = MathF.Abs(destination.X - feet.X) <= Stop(agent, body.Half.X, half => half.X) && MathF.Abs(destination.Y - place.Position.Y) < body.Half.Y * 2 + .5f;
        if (walk.Now >= walk.Steps.Count || (close && mover.IsGrounded && !walk.InAir))
        {
            agent.HasPath = false;
            if (close || !agent.Partial) agent.Asked = false;
            return;
        }
        agent.HasPath = true;
        agent.RemainingDistance = Remaining(feet, walk);
        var step = walk.Steps[walk.Now];
        var previous = walk.Now > 0 ? walk.Steps[walk.Now - 1].Point : feet;
        float across = step.Point.X - feet.X;
        float speed = Math.Max(mover.Speed, .1f);
        switch (step.Kind)
        {
            case StepKind.Walk:
                agent.Move = new Vector2(Math.Clamp(across / .4f, -1, 1), 0);
                if (MathF.Abs(across) < .15f && MathF.Abs(step.Point.Y - feet.Y) < .6f) walk.Now++;
                break;
            case StepKind.Jump:
                if (!walk.InAir)
                {
                    float toTakeoff = previous.X - feet.X;
                    if (MathF.Abs(toTakeoff) > .3f && walk.Now > 0) agent.Move = new Vector2(Math.Clamp(toTakeoff / .4f, -1, 1), 0);
                    else if (mover.IsGrounded)
                    {
                        (walk.InAir, walk.Flight, agent.Jump) = (true, 0, true);
                        agent.Move = new Vector2(Math.Clamp(across / (step.Time * speed), -1, 1), 0);
                    }
                    break;
                }
                walk.Flight += delta;
                agent.Jump = walk.Flight < step.Time * .5f;
                agent.Move = new Vector2(Math.Clamp(across / (Math.Max(step.Time - walk.Flight, .08f) * speed), -1, 1), 0);
                Land(ref agent, walk, mover, step, feet);
                break;
            case StepKind.Fall:
                agent.Move = new Vector2(MathF.Abs(across) > .05f ? Math.Clamp(across / .3f, -1, 1) : 0, 0);
                if (!mover.IsGrounded) (walk.InAir, walk.Flight) = (true, walk.InAir ? walk.Flight + delta : 0);
                if (walk.InAir) Land(ref agent, walk, mover, step, feet);
                break;
        }
        Unstick(walk, agent, feet, mover.IsGrounded, delta);
    }

    /// <summary>
    /// Где остановиться: StoppingDistance между краями тел, если идёт за кем-то (иначе упирался бы в него и толкал),
    /// и до самой точки, если идёт в место.
    /// </summary>
    private float Stop(in NavAgent2D agent, float own, Func<Vector2, float> size) =>
        agent.StoppingDistance + (agent.Follow.Exists ? own + size(Body2D.Of(world, agent.Follow.Entity).Half) : 0);

    /// <summary>Приземлился: туда, куда целил, — следующий шаг; мимо — искать путь заново.</summary>
    private static void Land(ref NavAgent2D agent, Walk walk, in PlatformerMovement2D mover, FlatStep step, Vector2 feet)
    {
        if (!mover.IsGrounded || walk.Flight < .1f) return;
        walk.InAir = false;
        if (MathF.Abs(step.Point.X - feet.X) < .6f && MathF.Abs(step.Point.Y - feet.Y) < .4f) walk.Now++;
        else walk.Version = -1;
        agent.Jump = false;
    }

    /// <summary>Жмёт вперёд, а стоит на месте — путь заново.</summary>
    private static void Unstick(Walk walk, in NavAgent2D agent, Vector2 at, bool grounded, float delta)
    {
        bool trying = agent.Move.LengthSquared() > .01f && grounded;
        walk.Stuck = trying && Vector2.Distance(at, walk.LastPlace) < .02f ? walk.Stuck + delta : 0;
        walk.LastPlace = at;
    }

    private static float Remaining(Vector2 from, Walk walk)
    {
        float length = 0;
        for (int index = walk.Now; index < walk.Steps.Count; index++) (length, from) = (length + Vector2.Distance(from, walk.Steps[index].Point), walk.Steps[index].Point);
        return length;
    }
}
