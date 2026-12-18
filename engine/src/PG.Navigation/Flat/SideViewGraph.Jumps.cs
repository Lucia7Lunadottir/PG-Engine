using System.Numerics;

namespace PG.Navigation.Flat;

/// <summary>Прыжки графа вида сбоку: с какой площадки на какую долетит тело по настоящей дуге.</summary>
public sealed partial class SideViewGraph
{
    private void Jumps(CancellationToken stop)
    {
        float gravity = Math.Max(who.Gravity, .1f);
        float rise = who.JumpHeight * HeightMargin;
        float launch = MathF.Sqrt(2 * gravity * rise);
        float run = who.Speed * SpeedMargin;
        float longest = run * (launch + MathF.Sqrt(launch * launch + 2 * gravity * FallLongest)) / gravity;
        var members = new Dictionary<int, List<int>>();
        for (int node = 0; node < nodes.Count; node++)
            if (Candidate(node))
            {
                if (!members.TryGetValue(groups[node], out var list)) members[groups[node]] = list = [];
                list.Add(node);
            }
        foreach (var (_, takeoffs) in members)
            foreach (int takeoff in takeoffs)
            {
                stop.ThrowIfCancellationRequested();
                var best = new Dictionary<int, Edge>();
                foreach (var (group, landings) in members)
                {
                    if (group == groups[takeoff]) continue;
                    foreach (int landing in landings)
                    {
                        var way = Feet(landing) - Feet(takeoff);
                        if (way.Y > rise || MathF.Abs(way.X) > longest || way.Y < -FallLongest) continue;
                        float time = (launch + MathF.Sqrt(launch * launch - 2 * gravity * way.Y)) / gravity;
                        if (MathF.Abs(way.X) > run * time || !Arc(takeoff, way, launch, gravity, time)) continue;
                        float cost = way.Length() + .6f;
                        if (!best.TryGetValue(group, out var known) || cost < known.Cost) best[group] = new Edge(landing, StepKind.Jump, cost, time);
                    }
                }
                edges[takeoff].AddRange(best.Values);
            }
    }

    /// <summary>Откуда прыгать и куда приземляться: края площадок и каждая третья клетка.</summary>
    private bool Candidate(int node)
    {
        var (x, y) = nodes[node];
        bool edge = !nodeAt.ContainsKey(Key(x - 1, y)) || !nodeAt.ContainsKey(Key(x + 1, y));
        return edge || x % 3 == 0;
    }

    /// <summary>Тело пролетает по дуге и нигде не задевает стену.</summary>
    private bool Arc(int takeoff, Vector2 way, float launch, float gravity, float time)
    {
        var start = Feet(takeoff);
        float across = way.X / time;
        int samples = Math.Max(4, (int)MathF.Ceiling((MathF.Abs(way.X) + launch * time) / (grid.Cell * .5f)));
        for (int sample = 1; sample < samples; sample++)
        {
            float moment = time * sample / samples;
            var at = start + new Vector2(across * moment, launch * moment - gravity * moment * moment / 2);
            var (x, y) = grid.CellOf(at + new Vector2(0, grid.Cell * .01f));
            if (!Fits(x, y)) return false;
        }
        return true;
    }
}
