using System.Collections.Concurrent;
using System.Diagnostics;
using PG.Core;
using PG.Core.Baking;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Отражённый свет сцены: следит, когда его пересчитать, и запекает по просьбе редактора.</summary>
public sealed class SceneLight(SceneView view, AssetLibrary assets, TerrainView lands, GlowLamps glow, ParticleLamps sparks, LightProbesView baked, ProbeLight probes, LiveLight live, Messages messages)
{
    private const double Calm = .4;                         // секунд тишины, прежде чем заново разложить сцену на кубики
    private const float Adapting = .05f;                    // какую часть разницы догонять за кадр
    private const int MostBaked = 200_000;                  // точек; больше — слишком долго
    private const float CubesPerStep = 2;                   // сколько кубиков на шаг точек

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly SceneBaker baker = new(view, assets, lands);
    private readonly List<BakeLamp> lamps = [];
    private readonly List<LightMover> movers = [];
    private readonly ConcurrentQueue<Action> finished = new();       // что сделать с готовым: другой поток рисовать не может
    private double? changed;                                // когда сцену поправили в последний раз; null — всё учтено
    private int building;
    private CancellationTokenSource? baking;

    /// <summary>Насколько светло вокруг камеры: 1 — как под открытым небом.</summary>
    public System.Numerics.Vector3 Around { get; private set; } = System.Numerics.Vector3.One;

    private void LookAround(bool alive, System.Numerics.Vector3 eye)
    {
        var now = scene is null || cells.Length == 0 ? System.Numerics.Vector3.One : EyeLight.Around(cells, eye, scene.Sky);
        Around = alive ? System.Numerics.Vector3.Lerp(Around, now, Adapting) : now;       // в игре — плавно: вышли из пещеры, туман не мигнёт
    }

    /// <summary>Сцену поправили.</summary>
    public void SceneChanged()
    {
        changed = clock.Elapsed.TotalSeconds;
        why = new System.Diagnostics.StackTrace(1, false).GetFrame(0)?.GetMethod() is { } m ? $"{m.DeclaringType?.Name}.{m.Name}" : "?";
    }

    private string why = "";            // кто сказал «сцена изменилась»: в консоль при пересборке света (её 16.12: пересобирается на паузе)

    /// <summary>В «Настройках» могли выключить живой свет.</summary>
    public void QualityChanged()
    {
        if (!Quality.Now.LiveLight && baked.Realtime is not null)
        {
            live.Stop();
            probes.Clear();
        }
        baked.Changed = true;
    }

    /// <summary>Раз в кадр. Кубики пересчитываются в стороне, когда сцену перестали менять; лампы — каждый кадр. alive — идёт игра.</summary>
    /// <remarks>eye — где камера: слои точек едут за ней.</remarks>
    public void Follow(bool alive, System.Numerics.Vector3 eye)
    {
        baked.Update();
        while (finished.TryDequeue(out var ready)) ready();
        if (baked.Realtime is not { } box || !Quality.Now.LiveLight)
        {
            (scene, cells, cubes) = (null, [], []);
            Around = System.Numerics.Vector3.One;
            glow.Show([]);
            return;
        }
        LookAround(alive, eye);
        baker.Lamps(lamps);
        sparks.AddTo(lamps);
        live.Light(lamps);
        if (box.Settings.Bool("MovingObjects", true)) baker.Movers(movers, eye);
        else movers.Clear();
        live.Move(movers);
        glow.Show(baker.Emitters);
        live.Quick = !alive;            // в редакторе кадры редки: свету надо успеть за несколько
        double now = clock.Elapsed.TotalSeconds;
        if (baked.Changed) (changed, why) = (now - Calm, "LightProbes shown or quality");
        baked.Changed = false;
        box.Entity.Transform.UpdateWorldMatrix();
        var size = SceneBaker.SizeOf(box.Settings);
        var low = box.Entity.Transform.WorldMatrix.TranslationVector.ToNumerics() - size / 2;
        var plan = Cascades.Plan(low, size, Math.Max(.1f, box.Settings.Float("Step", 1)) * Quality.Now.PlasmaCoarse, eye);
        probes.ShowLive(plan, Math.Max(0, box.Settings.Float("Power", 1)));
        bool edited = changed is not null && now - changed >= Calm;
        (clusters.Denoise, live.Denoise) = (Denoising(box.Settings), Math.Clamp(box.Settings.Float("DenoiseStrength", .5f), 0, 1));
        FollowRealtime(alive, edited, plan, eye, box.Settings);      // живой свет один (Realtime): Plasma и Clusters — его старые имена
    }

    /// <summary>Шумоподавитель из настроек Light Probes: проходов (сила 0 — ни одного) и вес самой точки.</summary>
    private static (int Passes, float Self) Denoising(ComponentReader c)
    {
        float strength = Math.Clamp(c.Float("DenoiseStrength", .5f), 0, 1);
        return (strength <= 0 ? 0 : (int)Math.Clamp(c.Float("DenoisePasses", 2), 0, 4), ProbeDenoise.SelfWeight(strength));
    }

    /// <summary>
    /// Живой свет Realtime (её решение 10.12: «зачем разделение на Clusters и Plasma?»): неподвижный мир — по кластерам
    /// (ClusterLight: без шума, сразу, почти без видеокарты), а лучи видеокарты (LiveLight) — только возле движущихся предметов.
    /// Предметы остановились — через секунду кластеры снова пишут свой ровный свет туда, где проходили лучи.
    /// </summary>
    private void FollowRealtime(bool alive, bool edited, Cascade[] plan, System.Numerics.Vector3 eye, ComponentReader settings)
    {
        // таблица кластеров строится заново (правка стен, 5–8 с на её сцене) — лучи считают весь свет, как раньше Plasma:
        // перемена видна за секунду-две; таблица готова — снова только возле движущихся предметов
        live.MoversOnly = !clusters.Remaking;
        if (edited || scene is null)
        {
            if (edited) Console.Error.WriteLine($"light: walls collected again — {why}");
            scene = baker.Collect();
            changed = null;
        }
        clusters.Follow(scene, edited, plan, lamps, eye);
        bool moved = !Covers(cubes, plan) && clock.Elapsed.TotalSeconds - cubesAt > CubesPause;
        if ((edited || moved) && Interlocked.Exchange(ref building, 1) == 0) Build(scene, plan, settings);      // кубики — для лучей возле предметов
        Settle(movers.Count > 0 && live.Unsettled);
        if (!alive && (changed is not null || clusters.Busy || building == 1 || !finished.IsEmpty || live.Unsettled))
            messages.Send(new { type = "again", soon = true });
    }

    private double? lastMove;                               // когда предметы двигались в последний раз

    /// <summary>Предметы постояли секунду — кластеры пишут свой свет заново: следы лучей рядом с ними уходят.</summary>
    private void Settle(bool moving)
    {
        double now = clock.Elapsed.TotalSeconds;
        if (moving) lastMove = now;
        else if (lastMove is { } then && now - then > 1)
        {
            clusters.Rewrite();
            lastMove = null;
        }
    }

    private readonly ClusterLight clusters = new(probes);
    private BakeScene? scene;                               // сцена на момент последней правки: камера едет, а она та же
    private Cascade[] cubes = [];                           // для каких слоёв разложены кубики
    private ColorCells[] cells = [];

    /// <summary>Кубики разложены с запасом: пока слой не отъехал дальше, они годятся.</summary>
    private static bool Covers(Cascade[] cubes, Cascade[] plan) => cubes.Length == plan.Length && cubes.Zip(plan).All(p => p.First.SameLattice(p.Second)
        && Math.Max(Math.Abs(p.First.FirstX - p.Second.FirstX), Math.Max(Math.Abs(p.First.FirstY - p.Second.FirstY), Math.Abs(p.First.FirstZ - p.Second.FirstZ))) <= Spare);

    private static ColorCells Cubes(BakeScene from, Cascade layer, float spare, float cube) =>
        ColorCells.Make(from, layer.Start - new System.Numerics.Vector3(spare), layer.Size + new System.Numerics.Vector3(spare * 2), cube);

    private const double CubesPause = .5;                   // секунд между раскладками, пока камера летит
    private double cubesAt = double.NegativeInfinity;
    private const int Spare = 4;                            // на сколько точек кубиков больше с каждой стороны

    /// <summary>Разложить сцену на цветные кубики: вокруг каждого слоя точек свой набор.</summary>
    private void Build(BakeScene from, Cascade[] plan, ComponentReader c)
    {
        cubesAt = clock.Elapsed.TotalSeconds;
        int rays = (int)Math.Clamp(c.Float("LiveRays", 64) / Quality.Now.PlasmaCoarse, 8, 256), each = (int)Math.Clamp(c.Float("PointsPerFrame", 512), 64, 8192), lag = (int)Math.Clamp(c.Float("Lag", 0), 0, 60);
        PG.Core.BackgroundWork.Run(() =>
        {
            try
            {
                var made = plan.Select(layer => Cubes(from, layer, plan.Length > 1 ? Spare * layer.Step : 0, layer.Step / CubesPerStep)).ToArray();
                var boxes = new BoxScene(made);
                finished.Enqueue(() =>
                {
                    if (baked.Realtime is null) return;
                    var old = cells;
                    (cubes, cells) = (plan, made);
                    live.Show(made, boxes, rays, each, lag);
                    foreach (var replaced in old) replaced.Release();       // прежние кубики никто больше не читает: массивы — следующей раскладке
                });
            }
            finally
            {
                building = 0;
            }
        });
    }

    /// <summary>Запечь свет: сцена собирается сейчас, лучи считаются в стороне и рисовать не мешают.</summary>
    public void Bake(ComponentReader request)
    {
        baking?.Cancel();
        var (id, file) = (request.Text("id", ""), request.Text("file", ""));
        if (!request.Bool("on", true) || assets.Folder is not { } folder || !view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue("LightProbes", out var json))
            return;
        var c = new ComponentReader(json);
        var grid = SceneBaker.GridOf(view.Find(id)!, c, MostBaked);
        float wanted = Math.Max(.1f, c.Float("Step", 1));
        if (grid.Step > wanted * 1.01f) messages.Send(new { type = "bake", id, part = 0f, coarse = grid.Step, wanted });      // коробка велика: шаг огрублён
        var collector = new SceneBaker(view, assets, lands);
        var all = collector.Collect();
        var lit = new List<BakeLamp>();
        collector.Lamps(lit);           // и светящиеся предметы: в кубики они не идут, их свет — лампы внутри них
        all = all with { Lamps = lit };
        int rays = (int)Math.Clamp(c.Float("Rays", 256), 16, 8192), bounces = (int)Math.Clamp(c.Float("Bounces", 3), 1, 8);
        var stop = (baking = new CancellationTokenSource()).Token;
        Task.Run(() =>
        {
            try
            {
                var found = new LightBaker(all) { Denoise = Denoising(c) }.Bake(grid, rays, bounces, part => messages.Send(new { type = "bake", id, part }), stop);
                ProbeFile.Write(Path.Combine(folder, file), grid, found);
                messages.Send(new { type = "bake", id, file, part = 1 });
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                messages.Send(new { type = "bake", id, error = e.Message });
            }
        }, stop);
    }
}
