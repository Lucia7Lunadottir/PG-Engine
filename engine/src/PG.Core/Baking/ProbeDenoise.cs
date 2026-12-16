using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Шумоподавитель отражённого света в точках сетки (её слова 10.12: «шумоподавитель — самый главный инструмент в случае освещения»).
/// Каждая точка смешивается со своими шестью соседями, но только с теми, кого видит: до первой стены по этой оси дальше шага,
/// и сосед не внутри стены. Сквозь стену не размывает — свет улицы в комнату не попадает. Нужен и запеканию, и кластерам, и Plasma.
/// </summary>
public static class ProbeDenoise
{
    private const float FarRoom = 1000;

    /// <summary>Сила из настройки Light Probes (0 — выключен, 1 — сильнее всего) -> вес самой точки против каждого соседа.</summary>
    public static float SelfWeight(float strength) => .5f + 5.5f * (1 - Math.Clamp(strength, 0, 1));

    /// <summary>Сколько метров свободно до первого треугольника по +X, +Y, +Z (Plus) и −X, −Y, −Z (Minus).</summary>
    public static (Vector3 Plus, Vector3 Minus) Room(RayTree tree, Vector3 from)
    {
        float Along(Vector3 way) => tree.Cast(from, way, FarRoom) is { Triangle: >= 0 } hit ? hit.Distance : FarRoom;
        return (new Vector3(Along(Vector3.UnitX), Along(Vector3.UnitY), Along(Vector3.UnitZ)), new Vector3(Along(-Vector3.UnitX), Along(-Vector3.UnitY), Along(-Vector3.UnitZ)));
    }

    /// <summary>Обычная сетка (запекание): rounds проходов; точки внутри стен не трогает и соседям не отдаёт.</summary>
    public static Probe[] Smooth(ProbeGrid grid, Probe[] probes, bool[] inside, (Vector3 Plus, Vector3 Minus)[] room, int rounds, float self = 2)
    {
        var now = probes;
        for (int round = 0; round < rounds; round++)
        {
            var next = new Probe[now.Length];
            Parallel.For(0, now.Length, PG.Core.BackgroundWork.Options(), i =>
            {
                int x = i % grid.X, y = i / grid.X % grid.Y, z = i / grid.X / grid.Y;
                next[i] = inside[i] ? now[i] : Mix(now[i], room[i], grid.Step, self, (axis, sign) =>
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

    /// <summary>Соседи точки: свет соседа по оси (0 — X, 1 — Y, 2 — Z) в сторону sign (−1 или 1); null — соседа нет.</summary>
    public interface INeighbours
    {
        Probe? At(int axis, int sign);
    }

    /// <summary>Соседи, заданные функцией: удобно там, где считают редко (запекание).</summary>
    private readonly struct Asked(Func<int, int, Probe?> neighbour) : INeighbours
    {
        public Probe? At(int axis, int sign) => neighbour(axis, sign);
    }

    /// <summary>Одна точка с видимыми соседями. neighbour(ось, знак) — свет соседа или null, если его нет.</summary>
    public static Probe Mix(Probe mine, (Vector3 Plus, Vector3 Minus) room, float step, float self, Func<int, int, Probe?> neighbour) =>
        Mix(mine, room, step, self, new Asked(neighbour));

    /// <summary>
    /// То же, но соседи — структурой: без функции и замыкания на каждую точку. Живой свет зовёт это на каждую из ста тысяч точек
    /// при каждом пересчёте, и замыкания были сотнями мегабайт мусора (замер 15.12).
    /// </summary>
    public static Probe Mix<T>(Probe mine, (Vector3 Plus, Vector3 Minus) room, float step, float self, T neighbours) where T : struct, INeighbours
    {
        var (r, g, b, weight) = (mine.R * self, mine.G * self, mine.B * self, self);
        for (int axis = 0; axis < 3; axis++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                if ((sign > 0 ? room.Plus : room.Minus)[axis] < step * .95f) continue;      // стена ближе соседа
                if (neighbours.At(axis, sign) is not { } other) continue;
                (r, g, b, weight) = (r + other.R, g + other.G, b + other.B, weight + 1);
            }
        return new Probe(r / weight, g / weight, b / weight);
    }
}
