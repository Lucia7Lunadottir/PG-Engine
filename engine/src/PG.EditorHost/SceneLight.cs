using System.Collections.Concurrent;
using System.Diagnostics;
using PG.Core;
using PG.Core.Baking;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Отражённый свет сцены: следит, когда его пересчитать, и запекает по просьбе редактора.</summary>
public sealed class SceneLight(SceneView view, AssetLibrary assets, TerrainView lands, LightProbesView baked, ProbeLight probes, LiveLight live, Messages messages)
{
    private const double Calm = .4;                         // секунд тишины, прежде чем заново разложить сцену на кубики
    private const int MostLive = 60_000, MostBaked = 200_000;       // точек; больше — слишком долго

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly SceneBaker baker = new(view, assets, lands);
    private readonly List<BakeLamp> lamps = [];
    private readonly ConcurrentQueue<Action> finished = new();       // что сделать с готовым: другой поток рисовать не может
    private double? changed;                                // когда сцену поправили в последний раз; null — всё учтено
    private int building;
    private CancellationTokenSource? baking;

    public void SceneChanged() => changed = clock.Elapsed.TotalSeconds;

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
    public void Follow(bool alive)
    {
        baked.Update();
        while (finished.TryDequeue(out var ready)) ready();
        if (baked.Realtime is not { } box || !Quality.Now.LiveLight) return;
        baker.Lamps(lamps);
        live.Light(lamps);
        live.Quick = !alive;            // в редакторе кадры редки: свету надо успеть за несколько
        double now = clock.Elapsed.TotalSeconds;
        if (baked.Changed) changed = now - Calm;
        baked.Changed = false;
        if (!alive && (changed is not null || building == 1 || live.Unsettled)) messages.Send(new { type = "again", soon = true });
        if (changed is null || now - changed < Calm || Interlocked.Exchange(ref building, 1) == 1) return;
        changed = null;
        Build(box.Entity, box.Settings);
    }

    /// <summary>Разложить сцену на цветные кубики.</summary>
    private void Build(Stride.Engine.Entity box, ComponentReader c)
    {
        var grid = SceneBaker.GridOf(box, c, MostLive);
        var (scene, size, power) = (baker.Collect(), new System.Numerics.Vector3(grid.X - 1, grid.Y - 1, grid.Z - 1) * grid.Step, Math.Max(0, c.Float("Power", 1)));
        int rays = (int)Math.Clamp(c.Float("LiveRays", 32), 8, 256), each = (int)Math.Clamp(c.Float("PointsPerFrame", 512), 64, 8192);
        Task.Run(() =>
        {
            try
            {
                var cells = ColorCells.Make(scene, grid.Start, size, grid.Step / 2);
                finished.Enqueue(() =>
                {
                    if (baked.Realtime is null) return;
                    probes.ShowLive(grid, power);
                    live.Show(grid, cells, rays, each);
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
        if (!request.Bool("on", true) || assets.Folder is not { } folder || !view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue("LightProbes", out var json)) return;
        var c = new ComponentReader(json);
        var grid = SceneBaker.GridOf(view.Find(id)!, c, MostBaked);
        var scene = new SceneBaker(view, assets, lands).Collect();
        int rays = (int)Math.Clamp(c.Float("Rays", 256), 16, 8192), bounces = (int)Math.Clamp(c.Float("Bounces", 3), 1, 8);
        var stop = (baking = new CancellationTokenSource()).Token;
        Task.Run(() =>
        {
            try
            {
                var found = new LightBaker(scene).Bake(grid, rays, bounces, part => messages.Send(new { type = "bake", id, part }), stop);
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
