using System.Numerics;
using PG.Core.Terrains;

namespace PG.EditorHost.SceneTools.Brushes;

/// <summary>
/// Где луч из камеры встречает землю: шаги по лучу всё длиннее (близко — точно, далеко — быстро), потом уточнение между
/// двумя последними шагами (как editor: core/land/ground.py, raycast). Без земли — плоскость y = 0.
/// </summary>
public static class GroundRay
{
    private const int Steps = 1500;
    private const float Limit = 5000;

    public static Vector3? Hit(Vector3 start, Vector3 direction, IReadOnlyCollection<LandGrid> lands)
    {
        var d = Vector3.Normalize(direction);
        if (lands.Count == 0)
        {
            float t = MathF.Abs(d.Y) > 1e-6f ? -start.Y / d.Y : -1;
            return t is > 0 and < Limit ? start + d * t : null;
        }
        double previousT = 0, previousGap = 0;
        for (int n = 0; n < Steps; n++)
        {
            double t = .1 * Math.Pow(Limit / .1, n / (double)(Steps - 1));
            var at = start + d * (float)t;
            double gap = at.Y - Height(lands, at.X, at.Z);
            if (gap <= 0)
            {
                if (n == 0) return start;
                double k = previousGap / (previousGap - gap);
                var hit = start + d * (float)(previousT + (t - previousT) * k);
                return new Vector3(hit.X, (float)Height(lands, hit.X, hit.Z), hit.Z);
            }
            (previousT, previousGap) = (t, gap);
        }
        return null;
    }

    /// <summary>Самая высокая земля над точкой; нет земли — 0.</summary>
    public static double Height(IEnumerable<LandGrid> lands, double x, double z)
    {
        double best = double.NaN;
        foreach (var land in lands)
            if (Sample(land, x, z) is { } h && (double.IsNaN(best) || h > best)) best = h;
        return double.IsNaN(best) ? 0 : best;
    }

    /// <summary>Высота земли в точке мира (между узлами сетки — по соседним четырём); null — за краем.</summary>
    public static double? Sample(LandGrid land, double x, double z)
    {
        double u = (x - land.CenterX) / land.Size + .5, v = (z - land.CenterZ) / land.Size + .5;
        if (u < 0 || u > 1 || v < 0 || v > 1) return null;
        double gx = u * land.Cells, gz = v * land.Cells;
        int ix = Math.Min((int)gx, land.Cells - 1), iz = Math.Min((int)gz, land.Cells - 1);
        double fx = gx - ix, fz = gz - iz;
        float H(int c, int r) => land.Heights[r * land.Side + c];
        double top = H(ix, iz) * (1 - fx) + H(ix + 1, iz) * fx, low = H(ix, iz + 1) * (1 - fx) + H(ix + 1, iz + 1) * fx;
        return top * (1 - fz) + low * fz + land.CenterY;
    }
}
