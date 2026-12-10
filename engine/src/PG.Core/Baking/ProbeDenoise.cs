using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Шумоподавитель отражённого света в точках сетки (её слова 10.12: «шумоподавитель — самый главный инструмент в случае освещения»).
/// Каждая точка смешивается со своими шестью соседями, но только с теми, кого видит: до первой стены по этой оси дальше шага,
/// и сосед не внутри стены. Сквозь стену не размывает — свет улицы в комнату не попадает. Нужен и запеканию, и кластерам, и Plasma.
/// </summary>
public static class ProbeDenoise
{
    private const float FarRoom = 1000, Self = 2;

    /// <summary>Сколько метров свободно до первого треугольника по +X, +Y, +Z (Plus) и −X, −Y, −Z (Minus).</summary>
    public static (Vector3 Plus, Vector3 Minus) Room(RayTree tree, Vector3 from)
    {
        float Along(Vector3 way) => tree.Cast(from, way, FarRoom) is { Triangle: >= 0 } hit ? hit.Distance : FarRoom;
        return (new Vector3(Along(Vector3.UnitX), Along(Vector3.UnitY), Along(Vector3.UnitZ)), new Vector3(Along(-Vector3.UnitX), Along(-Vector3.UnitY), Along(-Vector3.UnitZ)));
    }

    /// <summary>Обычная сетка (запекание): rounds проходов; точки внутри стен не трогает и соседям не отдаёт.</summary>
    public static Probe[] Smooth(ProbeGrid grid, Probe[] probes, bool[] inside, (Vector3 Plus, Vector3 Minus)[] room, int rounds)
    {
        var now = probes;
        for (int round = 0; round < rounds; round++)
        {
            var next = new Probe[now.Length];
            Parallel.For(0, now.Length, i =>
            {
                int x = i % grid.X, y = i / grid.X % grid.Y, z = i / grid.X / grid.Y;
                next[i] = inside[i] ? now[i] : Mix(now[i], room[i], grid.Step, (axis, sign) =>
                {
                    var (a, b, c) = (x + (axis == 0 ? sign : 0), y + (axis == 1 ? sign : 0), z + (axis == 2 ? sign : 0));
                    if (a < 0 || b < 0 || c < 0 || a >= grid.X || b >= grid.Y || c >= grid.Z) return null;
                    int other = a + grid.X * (b + grid.Y * c);
                    return inside[other] ? null : now[other];
                });
            });
            now = next;
        }
        return now;
    }

    /// <summary>Одна точка с видимыми соседями. neighbour(ось, знак) — свет соседа или null, если его нет.</summary>
    public static Probe Mix(Probe mine, (Vector3 Plus, Vector3 Minus) room, float step, Func<int, int, Probe?> neighbour)
    {
        var (r, g, b, weight) = (mine.R * Self, mine.G * Self, mine.B * Self, Self);
        for (int axis = 0; axis < 3; axis++)
            foreach (int sign in (int[])[-1, 1])
            {
                if ((sign > 0 ? room.Plus : room.Minus)[axis] < step * .95f) continue;      // стена ближе соседа
                if (neighbour(axis, sign) is not { } other) continue;
                (r, g, b, weight) = (r + other.R, g + other.G, b + other.B, weight + 1);
            }
        return new Probe(r / weight, g / weight, b / weight);
    }
}
