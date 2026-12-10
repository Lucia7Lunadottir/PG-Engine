using PG.Core.Baking;
using PG.Rendering;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace PG.EditorHost;

/// <summary>
/// Режим Light Probes «Clusters» (её идея 10.12, как Enlighten): отражённый свет по кластерам, а не лучами Plasma.
/// Кластеры и их таблица строятся в стороне — с запасом вокруг камеры, заново только после правки сцены или когда камера ушла далеко.
/// Строки точек сетки хранятся по клеткам решётки: слой сдвинулся — считаются только новые, ближние к камере первыми, порциями,
/// и свет появляется вокруг камеры почти сразу. Паузы нет: до готовности горит прежний свет. Свет пересчитывается тоже в стороне
/// и только когда он поменялся — в покое не стоит ничего.
/// </summary>
public sealed class ClusterLight(ProbeLight probes)
{
    private const int LinkRays = 128, PointRays = 128, Portion = 4096;
    private const float Smallest = .75f, PerStep = 1.5f, Room = .5f;    // запас области кластеров — половина дальнего слоя с каждой стороны

    private ProbeRows rows = new();

    /// <summary>PG_LIGHT_TIMES=1 — печатать, сколько длится каждый шаг пересборки (для замеров).</summary>
    private static readonly bool Times = Environment.GetEnvironmentVariable("PG_LIGHT_TIMES") == "1";
    private BakeScene? built;
    private ClusterScene? scene;
    private ClusterSolver? solver;
    private (Vector3 Low, Vector3 High) area;
    private Cascade[] shown = [];
    private Task? building, solving;
    private CancellationTokenSource? stop;
    private BakeLamp[] solvedLamps = [];
    private int written = -1;                       // для какого буфера точек свет записан (ProbeLight.Generation)
    private Vector4[] solvedSky = [];
    private volatile bool fresh;

    private (int Passes, float Self) denoise = (2, 2);

    /// <summary>Шумоподавитель из настроек Light Probes; поменяли — свет пересчитывается.</summary>
    public (int Passes, float Self) Denoise
    {
        get => denoise;
        set
        {
            if (value == denoise) return;
            denoise = value;
            fresh |= solver is not null;
        }
    }

    /// <summary>Таблица строится заново после правки сцены: пока она не готова, свет догоняют лучи (LiveLight целиком).</summary>
    public bool Remaking { get; private set; }

    /// <summary>Записать свет в точки заново (их меняли лучи возле движущихся предметов).</summary>
    public void Rewrite() => fresh |= solver is not null;

    /// <summary>Ещё считает: редактору нужен следующий кадр.</summary>
    public bool Busy => building is not null || solving is not null || fresh;

    /// <summary>Раз в кадр. from — сцена после последней правки, edited — её только что поправили; eye — камера.</summary>
    public void Follow(BakeScene from, bool edited, Cascade[] plan, IReadOnlyList<BakeLamp> lamps, Vector3 eye)
    {
        if (building is { IsCompleted: true }) building = null;
        if (solving is { IsCompleted: true }) solving = null;
        edited = edited && !Same(from, built);         // сила или цвет лампы — не правка геометрии: таблицу не трогаем
        bool outside = scene is null || !Inside(plan, area);
        if (edited || outside)
        {
            if (edited || building is null) Build(from, plan, eye, whole: true);
        }
        else if (building is null && !plan.SequenceEqual(shown)) Build(from, plan, eye, whole: false);
        // буфер точек завели заново (слои сдвинулись, сменили режим) — записанный свет пропал: записать снова (её 10.12: свет
        // появлялся, только когда щёлкнешь по объекту)
        if (solver is not null && written != probes.Generation) fresh = true;
        if (solver is { } s && solving is null && (fresh || !lamps.SequenceEqual(solvedLamps) || !probes.Sky.SequenceEqual(solvedSky)))
        {
            (fresh, written) = (false, probes.Generation);
            (solvedLamps, solvedSky) = ([.. lamps], [.. probes.Sky]);
            var (all, sky, now) = (solvedLamps, solvedSky, shown);
            solving = Task.Run(() => Solve(s, now, all, sky));
        }
    }

    public void Stop()
    {
        stop?.Cancel();
        (scene, solver, building, solving, fresh, shown, built, written) = (null, null, null, null, false, [], null, -1);
        rows = new ProbeRows();
    }

    /// <summary>whole — сцену поправили или камера ушла далеко: кластеры заново; иначе только новые клетки слоёв.</summary>
    private void Build(BakeScene from, Cascade[] plan, Vector3 eye, bool whole)
    {
        stop?.Cancel();
        var token = (stop = new CancellationTokenSource()).Token;
        Remaking |= whole;
        building = Task.Run(() =>
        {
            try
            {
                if (whole)
                {
                    Remake(from, plan, eye, token);
                    return;
                }
                shown = plan;
                Fill(rows, scene!, plan, eye, true, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Console.Error.WriteLine($"cluster light: {e.Message}");
            }
            finally
            {
                if (!token.IsCancellationRequested) Remaking = false;
            }
        }, token);
    }

    /// <summary>
    /// Кластеры заново. Прежнего света нет (первый раз) — показываем сразу, порциями от камеры; есть — новое заменит его целиком,
    /// только когда готово: до тех пор горит прежний свет, без вспышки пустых точек.
    /// </summary>
    private void Remake(BakeScene from, Cascade[] plan, Vector3 eye, CancellationToken token)
    {
        var far = plan[^1];
        var spare = far.Size * Room + new Vector3(far.Step * 2);
        var low = plan.Select(c => c.Start).Aggregate(Vector3.Min) - spare;
        var high = plan.Select(c => c.Start + c.Size).Aggregate(Vector3.Max) + spare;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var made = ClusterScene.Make(from, low, high, Math.Max(Smallest, plan[0].Step * PerStep));
        var makeTime = clock.Elapsed.TotalMilliseconds;
        var next = new ClusterSolver(made, ClusterLinks.Between(made, LinkRays, token));
        var linkTime = clock.Elapsed.TotalMilliseconds - makeTime;
        var ready = new ProbeRows();
        bool first = solver is null;
        if (first) (scene, solver, area, rows, built, shown) = (made, next, (low, high), ready, from, plan);
        Fill(ready, made, plan, eye, first, token);
        if (Times) Console.Error.WriteLine($"cluster times: make {makeTime:F0} ms, links {linkTime:F0} ms, points {clock.Elapsed.TotalMilliseconds - makeTime - linkTime:F0} ms, clusters {made.Count}, triangles {from.Points.Length / 3}");
        if (!first) (scene, solver, area, rows, built, shown, fresh) = (made, next, (low, high), ready, from, plan, true);
    }

    /// <summary>Досчитать строки точек, ближние к камере первыми; show — каждую порцию сразу в свет.</summary>
    private void Fill(ProbeRows into, ClusterScene made, Cascade[] plan, Vector3 eye, bool show, CancellationToken token)
    {
        fresh |= show;
        foreach (var portion in into.Missing(plan, eye, Portion))
        {
            into.Add(portion, ClusterLinks.ForPoints(made, portion.Select(c => c.Place).ToArray(), PointRays, token));
            fresh |= show;
        }
    }

    /// <summary>Та же геометрия и те же цвета: сцену поправили, но таблице это безразлично (передвинули лампу, сменили её силу).</summary>
    private static bool Same(BakeScene now, BakeScene? before) =>
        before is not null && now.Points.AsSpan().SequenceEqual(before.Points) && now.Colors.AsSpan().SequenceEqual(before.Colors)
        && (now.Glows ?? []).AsSpan().SequenceEqual(before.Glows ?? []);

    /// <summary>Все слои внутри области кластеров: камера ещё не ушла далеко.</summary>
    private static bool Inside(Cascade[] plan, (Vector3 Low, Vector3 High) area) =>
        plan.All(c => Vector3.Clamp(c.Start, area.Low, area.High) == c.Start && Vector3.Clamp(c.Start + c.Size, area.Low, area.High) == c.Start + c.Size);

    private void Solve(ClusterSolver s, Cascade[] plan, BakeLamp[] lamps, Vector4[] sky)
    {
        static Vector3 Color(Vector4 v) => new Vector3(v.X, v.Y, v.Z) * PG.Rendering.Views.SkyView.LightPower;     // как у Plasma (LiveLight.Dim)
        (rows.Denoise, s.Denoise) = (denoise, denoise.Passes > 0 ? denoise.Self : 0);
        s.Solve(lamps, Color(sky[0]), Color(sky[1]), Color(sky[2]));
        for (int layer = 0; layer < plan.Length; layer++)
        {
            var light = rows.Rows(s, plan[layer], layer, out var sight);
            probes.Write(plan, layer, light, sight);
        }
    }
}
