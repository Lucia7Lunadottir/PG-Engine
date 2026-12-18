using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG.Navigation.Flat;

/// <summary>Агент вида сверху: идёт по точкам пути и расходится с другими.</summary>
public sealed partial class Navigator2D
{
    private void TopDown(Entity entity, ref NavAgent2D agent, Walk walk, float delta)
    {
        ref readonly var place = ref entity.GetComponent<Transform>();
        var body = Body2D.Of(world, entity);
        var at = body.Center(place);
        float radius = Math.Max(body.Half.X, body.Half.Y) * .9f;
        var destination = new Vector2(agent.Destination.X, agent.Destination.Y);
        if (NeedsPath(agent, walk))
        {
            agent.Partial = !planner!.Path(at, destination, radius, walk.Points);
            Planned(ref agent, walk);
        }
        while (walk.Now < walk.Points.Count - 1 && Vector2.Distance(at, walk.Points[walk.Now]) < .25f) walk.Now++;
        float left = 0;
        var from = at;
        for (int index = walk.Now; index < walk.Points.Count; index++) (left, from) = (left + Vector2.Distance(from, walk.Points[index]), walk.Points[index]);
        agent.RemainingDistance = left;
        if (walk.Points.Count == 0 || Vector2.Distance(at, destination) <= Stop(agent, radius, half => Math.Max(half.X, half.Y)) || (agent.Partial && left < .25f))
        {
            agent.HasPath = false;
            agent.Asked = false;
            return;
        }
        agent.HasPath = true;
        var way = walk.Points[walk.Now] - at;
        var move = way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : Vector2.Zero;
        if (agent.Avoid) move += Apart(entity.Id, at, radius) * 1.5f;
        if (move.LengthSquared() > 1) move = Vector2.Normalize(move);
        agent.Move = move * Math.Clamp(left / 1f, .35f, 1);
        Unstick(walk, agent, at, true, delta);
    }

    /// <summary>Где сейчас все агенты вида сверху и препятствия: от них расходятся.</summary>
    private void Crowd()
    {
        crowd.Clear();
        foreach (var entity in agents.Entities)
            if (entity.HasComponent<TopDownMovement2D>())
            {
                var body = Body2D.Of(world, entity);
                crowd.Add((body.Center(entity.GetComponent<Transform>()), Math.Max(body.Half.X, body.Half.Y), entity.Id));
            }
        foreach (var entity in obstacles.Entities)
        {
            var at = entity.GetComponent<Transform>().Position;
            crowd.Add((new Vector2(at.X, at.Y), entity.GetComponent<NavObstacle>().Radius, entity.Id));
        }
    }

    private Vector2 Apart(int self, Vector2 at, float radius)
    {
        var push = Vector2.Zero;
        foreach (var (other, otherRadius, id) in crowd)
        {
            if (id == self) continue;
            var away = at - other;
            float room = radius + otherRadius + .2f, distance = away.Length();
            if (distance >= room || distance < 1e-4f) continue;
            push += away / distance * (room - distance) / room;
        }
        return push;
    }
}
