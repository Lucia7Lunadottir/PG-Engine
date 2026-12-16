using System.Numerics;

namespace PG.Core.Baking;

/// <summary>
/// Свет по кластерам. Прямой свет ламп — в точках каждого кластера, с тенями; отскоки — суммой по таблице <see cref="ClusterLinks"/>,
/// без случайных лучей: ни шума, ни пятен, и новый свет готов сразу, а не за много кадров. Считает процессор: видеокарта свободна
/// (на Steam Deck упор в неё).
/// </summary>
public sealed class ClusterSolver(ClusterScene scene, ClusterLinks links)
{
    public const int Bounces = 3;

    /// <summary>Вес самого кластера против каждого соседа в шумоподавителе; 0 и меньше — выключен.</summary>
    public float Denoise { get; set; } = 2;

    private readonly Vector3[] light = new Vector3[scene.Count];
    private readonly Vector3[] direct = new Vector3[scene.Fine];
    private readonly Vector3[] next = new Vector3[scene.Fine];      // черновик отскоков: один на всё время, не на каждый пересчёт

    /// <summary>Свет, который отдаёт каждый кластер (мелкие, крупные, три неба).</summary>
    public IReadOnlyList<Vector3> Light => light;

    /// <summary>Пересчитать: лампы и три цвета неба (верх, горизонт, низ — как ProbeLight.Sky).</summary>
    public void Solve(IReadOnlyList<BakeLamp> lamps, Vector3 top, Vector3 horizon, Vector3 ground, CancellationToken stop = default)
    {
        // те же лампы, то же небо — свет кластеров тот же. Камера летит, и пересчёт зовут на каждую порцию новых точек сетки:
        // им нужен готовый свет кластеров, а не лучи теней из каждого кластера заново, на всех ядрах (её профайлер 16.12)
        var asked = (top, horizon, ground, Denoise);
        if (solved == asked && lamps.SequenceEqual(solvedLamps)) return;
        Parallel.For(0, scene.Fine, PG.Core.BackgroundWork.Options(-1, stop), c =>
        {
            var sum = Vector3.Zero;
            for (int p = 0; p < ClusterScene.LightSamples; p++)
                sum += LampShine.Direct(scene.Tree, lamps, scene.LightPoints[c * ClusterScene.LightSamples + p], scene.Normals[c]);
            direct[c] = sum / ClusterScene.LightSamples;
        });
        Array.Clear(light, 0, scene.SkyTop);           // каждый раз с нуля: свет зависит только от нынешних ламп, без хвоста прежних
        (light[scene.SkyTop], light[scene.SkyTop + 1], light[scene.SkyTop + 2]) = (top, horizon, ground);
        for (int bounce = 0; bounce <= Bounces; bounce++)
        {
            Parallel.For(0, scene.Fine, PG.Core.BackgroundWork.Options(), c => next[c] = scene.Glow[c] + scene.Albedo[c] * (direct[c] + Gather(links, c, light)));
            next.CopyTo(light, 0);
            Parents();
        }
        Smooth(next);
        (solved, solvedLamps) = (asked, [.. lamps]);
    }

    private (Vector3 Top, Vector3 Horizon, Vector3 Ground, float Denoise)? solved;      // для чего свет уже посчитан
    private BakeLamp[] solvedLamps = [];

    /// <summary>
    /// Шумоподавитель кластеров (её 10.12: пятна у прожектора): свет кластера — вместе с соседями на той же поверхности, которых
    /// он видит. Сквозь стену не смешивает: соседи найдены с проверкой лучом (ClusterScene.Neighbours).
    /// </summary>
    private void Smooth(Vector3[] spare)
    {
        if (Denoise <= 0) return;
        float Self = Denoise;
        Parallel.For(0, scene.Fine, PG.Core.BackgroundWork.Options(), c =>
        {
            var sum = light[c] * Self;
            foreach (int n in scene.Neighbours[c]) sum += light[n];
            spare[c] = sum / (Self + scene.Neighbours[c].Length);
        });
        spare.AsSpan(0, scene.Fine).CopyTo(light);
        Parents();
    }

    /// <summary>Свет крупного кластера — средний по его мелким, с весом площади.</summary>
    private void Parents()
    {
        for (int k = scene.Fine; k < scene.SkyTop; k++) light[k] = Vector3.Zero;
        for (int c = 0; c < scene.Fine; c++) light[scene.Parent[c]] += light[c] * scene.Area[c];
        for (int k = scene.Fine; k < scene.SkyTop; k++) light[k] /= MathF.Max(scene.Area[k], 1e-6f);
    }

    private static Vector3 Gather(ClusterLinks links, int row, Vector3[] light)
    {
        var sum = Vector3.Zero;
        for (int k = links.Start[row]; k < links.Start[row + 1]; k++)
            sum += light[links.Target[k]] * links.Weight[k].W;
        return sum;
    }

    /// <summary>Свет точки сетки links-строки row: L1 по трём цветам, как <see cref="Probe"/>.</summary>
    public Probe Point(ClusterLinks points, int row)
    {
        Vector4 r = default, g = default, b = default;
        for (int k = points.Start[row]; k < points.Start[row + 1]; k++)
        {
            var (w, l) = (points.Weight[k], light[points.Target[k]]);
            (r, g, b) = (r + w * l.X, g + w * l.Y, b + w * l.Z);
        }
        return new Probe(r, g, b);
    }
}
