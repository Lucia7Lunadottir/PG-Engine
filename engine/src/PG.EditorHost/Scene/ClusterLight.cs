using PG.Core.Baking;
using PG.Rendering;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace PG.EditorHost;

/// <summary>
/// Режим Light Probes «Clusters» (её идея 10.12, как Enlighten): отражённый свет по кластерам, а не лучами Plasma.
/// Кластеры и их таблица строятся в стороне — с запасом вокруг камеры, заново только после правки сцены или когда камера подходит
/// к краю запаса: новая таблица строится заранее, а точки тем временем досчитываются по прежней (<see cref="Ahead"/>).
/// Строки точек сетки хранятся по клеткам решётки: слой сдвинулся — считаются только новые, ближние к камере первыми, порциями,
/// и свет появляется вокруг камеры почти сразу. Паузы нет: до готовности горит прежний свет. Свет пересчитывается тоже в стороне
/// и только когда он поменялся — в покое не стоит ничего.
/// </summary>
public sealed class ClusterLight(ProbeLight probes)
{
    private const int LinkRays = 128, PointRays = 128, Portion = 4096;
    private const float Smallest = .75f, PerStep = 1.5f, Room = .5f;    // запас области кластеров — половина дальнего слоя с каждой стороны

    private ProbeRows rows = new();

    /// <summary>Для профайлера: сколько раз таблицу кластеров строили заново и сколько порций точек досчитали. В спокойной игре — 0.</summary>
    public static int Remakes, Portions;

    /// <summary>PG_LIGHT_TIMES=1 — печатать, сколько длится каждый шаг пересборки (для замеров).</summary>
    private static readonly bool Times = Environment.GetEnvironmentVariable("PG_LIGHT_TIMES") == "1";
    private BakeScene? built;
    private ClusterScene? scene;
    private ClusterSolver? solver;
    private (Vector3 Low, Vector3 High) area;
    private Cascade[] shown = [];
    private Task? building, solving;
    private Task? remaking;                         // таблица для нового места строится заранее, пока камера ещё внутри прежней области
    private CancellationTokenSource? stop, remakeStop;
    private Vector3 spare;                          // запас области кластеров вокруг слоёв: половина его — время построить таблицу заранее
    private BakeLamp[] solvedLamps = [];
    private int written = -1;                       // для какого буфера точек свет записан (ProbeLight.Generation)
    private Vector4[] solvedSky = [];
    private volatile bool fresh;
    private const double Pause = .2;                // секунд между пересчётами, если лампы не менялись
    private readonly System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();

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
    /// Это сама задача, а не флаг: флаг ставили при запуске и снимали, только если её не отменили, — а отменяют её и Stop()
    /// (сцену перезагрузили, запуск Play), и следующая стройка. Флаг залипал навсегда, лучи видеокарты считали весь мир:
    /// Plasma 106 мс на кадр в игре, хотя таблица давно готова (её профайлер 16.12: «пересборок 0, пересборка идёт: да»).
    public bool Remaking => remakeTask is { IsCompleted: false } && !lit;

    private volatile bool lit;                      // грубая таблица готова: свет есть, лучи видеокарты не нужны, хоть точная ещё строится
    private Task? remakeTask;
    private static ClusterLight? last;

    /// <summary>Для профайлера: таблица сейчас строится заново (тогда лучи видеокарты считают весь свет).</summary>
    public static bool RemakingNow => last?.Remaking ?? false;

    /// <summary>Для профайлера: сколько раз таблицу начинали строить заново (17.12: «пересборка идёт» долго при 0 готовых).</summary>
    public static int Restarts;

    /// <summary>Записать свет в точки заново (их меняли лучи возле движущихся предметов).</summary>
    public void Rewrite() => fresh |= solver is not null;

    /// <summary>Ещё считает: редактору нужен следующий кадр.</summary>
    public bool Busy => building is not null || remaking is not null || solving is not null || fresh;

    /// <summary>Раз в кадр. from — сцена после последней правки, edited — её только что поправили; eye — камера.</summary>
    public void Follow(BakeScene from, bool edited, Cascade[] plan, IReadOnlyList<BakeLamp> lamps, Vector3 eye)
    {
        if (building is { IsCompleted: true }) building = null;
        if (solving is { IsCompleted: true }) solving = null;
        if (remaking is { IsCompleted: true }) remaking = null;
        start = Start(plan, eye);
        edited = edited && !Same(from, built);         // сила или цвет лампы — не правка геометрии: таблицу не трогаем
        bool outside = scene is null || !Inside(plan, area);
        if (edited || (outside && remaking is null))        // таблицу уже строят заранее — дождёмся её, а не начнём вторую
        {
            if (edited || building is null) Build(from, plan, eye, whole: true, edited || scene is null);
        }
        else if (!outside)
        {
            if (remaking is null && !Inside(plan, (area.Low + spare * Early, area.High - spare * Early)))
                Ahead(from, plan, eye);
            if (building is null && (!plan.SequenceEqual(shown) || start < filled) && since.Elapsed.TotalSeconds >= Pause)
                Build(from, plan, eye, whole: false, false);
        }
        // буфер точек завели заново (слои сдвинулись, сменили режим) — записанный свет пропал: записать снова (её 10.12: свет
        // появлялся, только когда щёлкнешь по объекту)
        if (solver is not null && written != probes.Generation) fresh = true;
        bool waiting = fresh && since.Elapsed.TotalSeconds < Pause && lamps.SequenceEqual(solvedLamps);       // камера летит: новые клетки — порциями, не каждый кадр
        if (solver is { } s && solving is null && !waiting && (fresh || !lamps.SequenceEqual(solvedLamps) || !probes.Sky.SequenceEqual(solvedSky)))
        {
            (fresh, written) = (false, probes.Generation);
            since.Restart();
            (solvedLamps, solvedSky) = ([.. lamps], [.. probes.Sky]);
            var (all, sky, now) = (solvedLamps, solvedSky, shown);
            solving = PG.Core.BackgroundWork.Run(() => Solve(s, now, all, sky));
        }
    }

    /// <summary>
    /// С какого слоя считать точки. Быстро летим — ближние, мелкие слои останутся позади раньше, чем их досчитают: хватит дальних
    /// (шейдер там, где точки ещё нет, берёт следующий слой). Замедлились — досчитываются и ближние.
    /// </summary>
    private int Start(Cascade[] plan, Vector3 eye)
    {
        double passed = Math.Max(1e-3, pace.Elapsed.TotalSeconds);
        pace.Restart();
        float now = passed < .5 ? (float)(Vector3.Distance(eye, seen) / passed) : 0;
        speed += (now - speed) * (float)Math.Min(1, passed * 3);
        seen = eye;
        int from = 0;
        while (from < plan.Length - 1 && plan[from].Size.X / 2 < speed * Useful) from++;
        return from;
    }

    private const float Useful = 2;                 // слой, который камера пролетит быстрее, чем за столько секунд, считать незачем
    private readonly System.Diagnostics.Stopwatch pace = System.Diagnostics.Stopwatch.StartNew();
    private Vector3 seen;
    private float speed;
    private volatile int start, filled;             // с какого слоя считать сейчас и с какого посчитано

    public void Stop()
    {
        stop?.Cancel();
        remakeStop?.Cancel();
        (scene, solver, building, remaking, solving, fresh, shown, built, written, remakeTask) = (null, null, null, null, null, false, [], null, -1, null);
        rows = new ProbeRows();
    }

    /// <summary>whole — сцену поправили или камера ушла далеко: кластеры заново; иначе только новые клетки слоёв.</summary>
    private void Build(BakeScene from, Cascade[] plan, Vector3 eye, bool whole, bool changed)
    {
        stop?.Cancel();
        if (whole)                      // сцену поправили или камера уже снаружи: таблица, которую строили заранее, не нужна
        {
            remakeStop?.Cancel();
            remaking = null;
        }
        var token = (stop = new CancellationTokenSource()).Token;
        last = this;
        if (whole) Interlocked.Increment(ref Restarts);
        building = PG.Core.BackgroundWork.Run(() =>
        {
            try
            {
                if (whole)
                {
                    Remake(from, plan, eye, hurry: changed, token);
                    return;
                }
                shown = plan;
                Fill(rows, scene!, plan, eye, true, PointRays, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Console.Error.WriteLine($"cluster light: {e.Message}");
            }
        }, token);
        if (whole && changed) (remakeTask, lit) = (building, false);      // просто улетели далеко — прежний свет ещё годится, лучи видеокарты не нужны
        else if (whole) remakeTask = null;                // прежнюю пересборку только что отменили
    }

    private const float Early = .5f;                // начинать новую таблицу, когда слои прошли такую долю запаса области

    /// <summary>
    /// Камера подходит к краю области кластеров: строим таблицу для нового места заранее, на части ядер. Пока она строится,
    /// точки сетки досчитываются по прежней (Build, whole: false) — свет не отстаёт от камеры. Раньше таблицу начинали строить,
    /// только когда камера уже вышла из области: 5–7 секунд новых точек не было совсем, свет впереди не появлялся, а шейдер
    /// там, где точек нет, ищет свет по всем слоям — проход травы на видеокарте дорожал втрое (замер 15.12).
    /// </summary>
    private void Ahead(BakeScene from, Cascade[] plan, Vector3 eye)
    {
        remakeStop?.Cancel();
        var token = (remakeStop = new CancellationTokenSource()).Token;
        remaking = PG.Core.BackgroundWork.Run(() =>
        {
            try
            {
                Remake(from, plan, eye, hurry: false, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Console.Error.WriteLine($"cluster light: {e.Message}");
            }
        }, token);
    }

    /// <summary>
    /// Кластеры заново. Прежнего света нет (первый раз) — показываем сразу, порциями от камеры; есть — новое заменит его целиком,
    /// только когда готово: до тех пор горит прежний свет, без вспышки пустых точек.
    /// hurry — сцену поправили или света ещё нет: считаем на всех ядрах. Иначе камера просто улетела далеко, прежний свет
    /// ещё годится: занимаем четверть ядер, как для точек, — кадр важнее (её профайлер 16.12: «трава и Terrain лагают»).
    /// </summary>
    private void Remake(BakeScene from, Cascade[] plan, Vector3 eye, bool hurry, CancellationToken token)
    {
        Interlocked.Increment(ref Remakes);
        // спешим — половина ядер, а не все: на всех главный поток игры ждал своей очереди, рисование 35–62 мс на кадр
        // всё время постройки (её замер 16.12, процессор в энергосбережении); остальное — четверть, как для точек
        int threads = hurry ? Math.Max(1, Environment.ProcessorCount / 2) : ProbeRows.Threads.MaxDegreeOfParallelism;
        var far = plan[^1];
        var around = far.Size * Room + new Vector3(far.Step * 2);
        var low = plan.Select(c => c.Start).Aggregate(Vector3.Min) - around;
        var high = plan.Select(c => c.Start + c.Size).Aggregate(Vector3.Max) + around;
        float size = Math.Max(Smallest, plan[0].Step * PerStep);
        // запас ближнего кольца — путь камеры до следующей пересборки. Пока та строится, край ближнего слоя пару секунд
        // берёт свет у кластеров покрупнее: запас ещё и на это делал таблицу в 1,6 раза больше (её 22.12: «можно ещё меньше»)
        var travel = around * Early;
        var box = (low, high);
        if (hurry)
        {
            // света нет или стены поправили: сначала грубо (её 22.12: «вдалеке — гигантские кластеры»): кластеры вчетверо крупнее,
            // у точек вчетверо меньше лучей. Свет есть через доли секунды, и лучи видеокарты по всему миру больше не нужны
            Lay(from, plan, eye, box, around, ClusterRings.Around(plan, eye, size * Rough, travel), threads, PointRays / Rough, "rough", token);
            lit = true;
        }
        Lay(from, plan, eye, box, around, ClusterRings.Around(plan, eye, size, travel), threads, PointRays, "built", token);
    }

    private const int Rough = 4;                    // грубая таблица: во столько раз крупнее кластеры и меньше лучей у точек

    /// <summary>
    /// Таблица по кольцам и строки точек к ней. Света ещё нет — показываем сразу, порциями от камеры; есть — новая заменит
    /// прежнюю целиком, только когда готова: до тех пор горит прежний свет, без вспышки пустых точек.
    /// </summary>
    private void Lay(BakeScene from, Cascade[] plan, Vector3 eye, (Vector3 Low, Vector3 High) box, Vector3 around, ClusterRings rings, int threads, int rays, string name, CancellationToken token)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var made = ClusterScene.Make(from, box.Low, box.High, rings, threads);
        double makeTime = clock.Elapsed.TotalMilliseconds;
        var links = ClusterLinks.Between(made, LinkRays, token, threads);
        token.ThrowIfCancellationRequested();
        var next = new ClusterSolver(made, links);
        double linkTime = clock.Elapsed.TotalMilliseconds - makeTime;
        var ready = new ProbeRows();
        bool first = solver is null;
        if (first) (scene, solver, area, spare, rows, built, shown) = (made, next, box, around, ready, from, plan);
        Fill(ready, made, plan, eye, first, rays, token);
        double pointTime = clock.Elapsed.TotalMilliseconds - makeTime - linkTime;
        Console.Error.WriteLine($"cluster times ({name}): make {makeTime:F0} ms, links {linkTime:F0} ms, points {pointTime:F0} ms, clusters {made.Count}, triangles {from.Points.Length / 3}");
        token.ThrowIfCancellationRequested();        // пока строили, сцену поправили: эта таблица уже не про неё
        if (!first)
            (scene, solver, area, spare, rows, built, shown, fresh) = (made, next, box, around, ready, from, plan, true);
    }

    /// <summary>Досчитать строки точек, ближние к камере первыми; show — каждую порцию сразу в свет.</summary>
    private int Fill(ProbeRows into, ClusterScene made, Cascade[] plan, Vector3 eye, bool show, int rays, CancellationToken token)
    {
        int done = 0;
        fresh |= show;
        into.Forget(plan);
        filled = start;
        foreach (var portion in into.Missing(plan, eye, Portion, filled))
        {
            Interlocked.Increment(ref Portions);
            into.Add(portion, ClusterLinks.ForPoints(made, portion.Select(c => c.Place).ToArray(), rays, token, ProbeRows.Threads.MaxDegreeOfParallelism));
            fresh |= show;
            done++;
        }
        return done;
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
        rows.Stock = probes.Spare;          // массивы строк — из запаса: их вернут, когда отправят видеокарте
        s.Solve(lamps, Color(sky[0]), Color(sky[1]), Color(sky[2]));
        for (int layer = 0; layer < plan.Length; layer++)
        {
            var light = rows.Rows(s, plan[layer], layer, out var sight);
            probes.Write(plan, layer, light, sight);
        }
    }
}
