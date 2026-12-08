using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Слой световых точек. Точки стоят в узлах бесконечной решётки (нулевой узел — Origin), а слой показывает её кусок, начиная с узла First.
/// Слой едет за камерой, но точка, оставшаяся внутри, хранится на прежнем месте памяти: свет не считается заново.
/// </summary>
public readonly record struct Cascade(Vector3 Origin, float Step, int X, int Y, int Z, int FirstX, int FirstY, int FirstZ)
{
    public int Count => X * Y * Z;

    public Vector3 Start => Origin + new Vector3(FirstX, FirstY, FirstZ) * Step;

    /// <summary>Сколько места занимает, в метрах.</summary>
    public Vector3 Size => new Vector3(X - 1, Y - 1, Z - 1) * Step;

    public static Cascade Still(ProbeGrid grid) => new(grid.Start, grid.Step, grid.X, grid.Y, grid.Z, 0, 0, 0);

    /// <summary>Тот же слой, только переехал.</summary>
    public bool SameLattice(Cascade other) => this with { FirstX = 0, FirstY = 0, FirstZ = 0 } == other with { FirstX = 0, FirstY = 0, FirstZ = 0 };
}

/// <summary>Как разложить точки Plasma: вблизи камеры часто, дальше всё реже.</summary>
public static class Cascades
{
    /// <summary>Столько точек считаем целиком, без слоёв: комната, небольшой уровень.</summary>
    public const int Most = 60_000;

    /// <summary>Сколько слоёв бывает. То же число — в шейдерах LightSimpleAmbient и PgLive.</summary>
    public const int Levels = 3;

    /// <summary>Слой переезжает сразу на столько точек. Запас на это есть в шейдере LightSimpleAmbient.</summary>
    public const int Snap = 2;

    private const int NearWide = 48, NearTall = 32, Wide = 32, Tall = 16, Coarser = 3;
    private const float Finer = .5f;                                    // ближний слой чаще, чем просили: он маленький

    /// <summary>low и size — коробка, в которой свет нужен; eye — откуда смотрят.</summary>
    public static Cascade[] Plan(Vector3 low, Vector3 size, float step, Vector3 eye)
    {
        int Points(float length, float each) => (int)(length / each) + 2;
        if ((double)Points(size.X, step) * Points(size.Y, step) * Points(size.Z, step) <= Most)
            return [new Cascade(low, step, Points(size.X, step), Points(size.Y, step), Points(size.Z, step), 0, 0, 0)];
        step *= Finer;
        var result = new List<Cascade>();
        for (int level = 0; level < Levels; level++, step *= Coarser)
        {
            var all = (X: Points(size.X, step), Y: Points(size.Y, step), Z: Points(size.Z, step));
            var (wide, tall) = level == 0 ? (NearWide, NearTall) : (Wide, Tall);
            var own = (X: Math.Min(all.X, wide), Y: Math.Min(all.Y, tall), Z: Math.Min(all.Z, wide));
            var at = (eye - low) / step;
            result.Add(new Cascade(low, step, own.X, own.Y, own.Z, Window(all.X, own.X, at.X), Window(all.Y, own.Y, at.Y), Window(all.Z, own.Z, at.Z)));
            if (own == all) break;          // слой накрыл всю коробку
        }
        return [.. result];
    }

    /// <summary>С какого узла начать, чтобы камера была посередине, но из коробки не выйти.</summary>
    private static int Window(int all, int own, float at) => Math.Clamp((int)MathF.Floor((at - own / 2f) / Snap) * Snap, 0, all - own);
}
