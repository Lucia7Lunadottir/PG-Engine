using System.Text.Json;
using PG.Core;
using PG.Core.Baking;
using PG.Rendering;
using PG.Rendering.Assets;
using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Games;
using Stride.Graphics;
using Stride.Rendering.Compositing;
using Scene = Stride.Engine.Scene;

namespace PG.EditorHost;

/// <summary>Общее для редактора и игры: сцена, сообщения, передача картинки. Кадр — только по просьбе.</summary>
public abstract class HostGame(Messages messages, FrameMemory? memory) : Stride.Engine.Game
{
    private const int MaxSize = 4096, ProfileEvery = 12;
    private readonly LodSwitch lods = new();
    private PG.Rendering.Animation.ModelBatches batches = null!;
    private PG.Rendering.Animation.SceneFaces faces = null!;
    private TerrainView lands = null!;
    private GrassView grass = null!;
    private PG.Rendering.Mirrors.Mirrors mirrors = null!;
    private PG.Rendering.Shadows.CalmShadows shadows = null!;
    private ParticleView particles = null!;

    protected ParticleView ParticleSystems => particles;
    private LightProbesView baked = null!;
    private ProbeLight probes = null!;
    private long drawing;
    private readonly Texture?[] staging = new Texture?[2];
    private int copied;

    protected Messages Messages => messages;
    protected Profiler Profiler { get; } = new();
    protected Scene Scene { get; private set; } = null!;
    protected AssetLibrary Assets { get; private set; } = null!;
    protected SceneView SceneView { get; private set; } = null!;
    protected CameraComponent Camera { get; } = new() { NearClipPlane = .1f, FarClipPlane = 3000f, UseCustomViewMatrix = true };

    /// <summary>Редактор просит кадр: подготовить камеру и мир.</summary>
    protected abstract void Prepare(ComponentReader request);

    /// <summary>Сцена загружена целиком.</summary>
    protected virtual void SceneLoaded() { }

    /// <summary>В редакторе изменили объекты.</summary>
    protected virtual void SceneChanged(IEnumerable<string> ids) { }

    protected override void BeginRun()
    {
        base.BeginRun();
        var shaders = new ShaderSources(EffectSystem);
        shaders.AddBuiltIn();
        IsFixedTimeStep = false;        // темп задаёт редактор
        TreatNotFocusedLikeMinimized = false;
        Scene = new Scene();
        SceneSystem.SceneInstance = new SceneInstance(Services, Scene);
        Scene.Entities.Add(new Entity("Camera") { Camera });

        var materials = new Materials(GraphicsDevice, shaders);
        Assets = new AssetLibrary(GraphicsDevice, materials);
        Assets.ModelLoaded += (name, model) => messages.Send(new
        {
            type = "model", name,
            min = new[] { model.Min.X, model.Min.Y, model.Min.Z },
            max = new[] { model.Max.X, model.Max.Y, model.Max.Z },
        });
        batches = new PG.Rendering.Animation.ModelBatches(GraphicsDevice, Scene, materials.OutlineOf);
        probes = new ProbeLight(GraphicsDevice);
        live = new LiveLight(GraphicsDevice, probes);
        var primitives = new Primitives(GraphicsDevice);
        SceneView = new SceneView(Scene,
        [
            new MeshView(primitives, Assets, lods, batches),
            new LightView(GraphicsDevice),
            lands = new TerrainView(GraphicsDevice, Assets),
            grass = new GrassView(GraphicsDevice, Scene, lands),
            particles = new ParticleView(GraphicsDevice, Scene, Assets, primitives),
            baked = new LightProbesView(probes, live, Assets),
            new SkyView(GraphicsDevice, probes),
        ]);
        particles.Find = id => SceneView.Find(id);
        faces = new PG.Rendering.Animation.SceneFaces(SceneView);
        SetupDrawing();
        messages.Send(new { type = "ready", device = GraphicsDevice.Adapter.Description });
    }

    protected override void Update(GameTime time)
    {
        while (!Handle(messages.Take())) { }
        base.Update(time);
    }

    /// <summary>true — пора рисовать (или выходить).</summary>
    private bool Handle(JsonElement? message)
    {
        if (message is not { } m)
        {
            Exit();
            return true;
        }
        try
        {
            switch (m.GetProperty("type").GetString())
            {
                case "reset":
                    SceneView.Clear();
                    UseSettings(m);
                    if (m.TryGetProperty("project", out var project) && project.GetString() is { } folder)
                    {
                        Assets.Open(folder);
                        ShaderCache.Use(Assets.Folder);
                    }
                    SceneName = new ComponentReader(m).Text("scene", "");
                    Language = new ComponentReader(m).Text("language", "");
                    EditGraphs(m);
                    EditMaterials(m);
                    EditModels(m);
                    EditClips(m);
                    EditControllers(m);
                    UseActions(m);
                    UseProject(m);
                    if (m.TryGetProperty("mixer", out var mix)) MixerChanged(mix);
                    SceneView.Apply(m.GetProperty("entities"));
                    SceneLoaded();
                    return false;
                case "change":
                    if (!FollowsEditor) return false;
                    SceneView.Apply(m.GetProperty("entities"));
                    sceneChanged = clock.Elapsed.TotalSeconds;
                    SceneChanged(m.GetProperty("entities").EnumerateObject().Select(e => e.Name));
                    return false;
                case "models":
                    EditModels(m);
                    SceneView.Refresh("MeshRenderer");
                    return false;
                case "controllers":
                    EditControllers(m);
                    return false;
                case "prefabs":
                    UseProject(m);
                    return false;
                case "solo":
                    Solo(new ComponentReader(m).Text("id", ""));
                    return false;
                case "watch":
                    Watch(new ComponentReader(m).Text("id", ""));
                    return false;
                case "clips":
                    EditClips(m);
                    return false;
                case "preview":
                    Preview(new ComponentReader(m));
                    return false;
                case "clip":
                    TellClip(new ComponentReader(m));
                    return false;
                case "materials":
                    EditMaterials(m);
                    sceneChanged = clock.Elapsed.TotalSeconds;
                    SceneView.Refresh("MeshRenderer");
                    return false;
                case "mixer":
                    if (m.TryGetProperty("groups", out var groups)) MixerChanged(groups);
                    return false;
                case "sound":
                    SoundChanged(new ComponentReader(m));
                    return false;
                case "settings":
                    UseSettings(m);
                    return false;
                case "bake":
                    Bake(new ComponentReader(m));
                    return false;
                case "shaders":
                    EditGraphs(m);
                    SceneView.Refresh("MeshRenderer");
                    return false;
                case "actions":
                    UseActions(m);
                    return false;
                case "input":
                    InputChanged(m);
                    return false;
                case "watch_input":
                    WatchInput(new ComponentReader(m).Bool("on", true));
                    return false;
                case "pause":
                    Paused(new ComponentReader(m).Bool("on", true));
                    return false;
                case "step":
                    Step();
                    return false;
                case "select":
                    Selected(m.GetProperty("ids").EnumerateArray().Select(i => i.GetString() ?? ""));
                    return false;
                case "refresh":
                    FilesChanged();
                    sceneChanged = clock.Elapsed.TotalSeconds;
                    if (Assets.Refresh())
                    {
                        SceneView.Refresh("MeshRenderer");
                        SceneView.Refresh("Terrain");
                    }
                    return false;
                case "profile":
                    Profiler.Turn(new ComponentReader(m).Bool("on", true));
                    return false;
                case "frame":
                    Profiler.Begin();
                    Resize(new ComponentReader(m));
                    Prepare(new ComponentReader(m));
                    long start = Profiler.Start();
                    var eye = Matrix.Invert(Camera.ViewMatrix).TranslationVector;
                    lods.Update(eye, Camera.VerticalFieldOfView);
                    var back = GraphicsDevice.Presenter.BackBuffer;
                    Assets.Materials.Tick(clock.Elapsed.TotalSeconds);
                    grass.Update();
                    particles.Update(Passed());
                    baked.Update();
                    while (finished.TryDequeue(out var ready)) ready();
                    FollowLight();
                    lands.Update(eye, Camera.VerticalFieldOfView, back.Height);
                    faces.Update();
                    shadows.Every = Alive ? 1000.0 / Quality.Now.ShadowsPerSecond : 0;     // в редакторе кадры редки: там всегда свежие
                    mirrors.Update(Camera, (float)back.Width / back.Height, Alive);
                    if (mirrors.Unfinished) Messages.Send(new { type = "again" });
                    batches.Collect(new PG.Rendering.Animation.CameraCone(Camera.ViewMatrix, Camera.VerticalFieldOfView, (float)back.Width / back.Height, Camera.FarClipPlane) { Others = mirrors.Cones });
                    Profiler.End("culling", start);
                    drawing = Profiler.Start();
                    return true;
                default:
                    return false;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            Console.Error.WriteLine($"message failed: {e.Message}");
            return false;
        }
    }

    /// <summary>Правки в редакторе касаются и нас.</summary>
    protected virtual bool FollowsEditor => true;

    /// <summary>Как называется сцена, открытая в редакторе.</summary>
    protected string SceneName { get; private set; } = "";

    /// <summary>На каком языке показывать игру; пусто — на языке игрока.</summary>
    protected string Language { get; private set; } = "";

    /// <summary>Вернуть память, которая прежней сцене больше не нужна: модели, картинки, пачки.</summary>
    protected void CleanMemory()
    {
        batches.Trim();
        Assets.Trim(SceneView.Records.All.Values, ModelsInCode);
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    }

    /// <summary>Модели и материалы, которые держит код игры.</summary>
    protected virtual IEnumerable<(string Model, string Material)> ModelsInCode => [];

    protected PG.Rendering.Animation.ModelBatches Batches => batches;

    /// <summary>В сцене сейчас кто-то движется сам: идёт игра.</summary>
    protected virtual bool Alive => false;

    /// <summary>Кадры идут один за другим, и можно отдать прошлый. Иначе кадр может оказаться последним: нужен самый свежий.</summary>
    protected virtual bool Streams => false;

    /// <summary>Сколько времени прошло для частиц с прошлого кадра.</summary>
    protected virtual float Passed()
    {
        double now = clock.Elapsed.TotalSeconds;
        float delta = (float)Math.Min(.1, now - last);
        last = now;
        return delta;
    }

    private double last;

    /// <summary>Не рисовать тех, кто за стеной. Спрятанный появляется на кадр позже, поэтому в редакторе, где кадры редки, нельзя.</summary>
    protected virtual bool HidesBehindWalls => false;

    protected virtual void Paused(bool on) { }

    /// <summary>Один кадр на паузе.</summary>
    protected virtual void Step() { }

    /// <summary>Группы микшера.</summary>
    protected virtual void MixerChanged(JsonElement groups) { }

    /// <summary>Кнопки звука в редакторе: выключить, показывать громкость.</summary>
    protected virtual void SoundChanged(ComponentReader request) { }

    /// <summary>В редакторе выделили объекты.</summary>
    protected virtual void Selected(IEnumerable<string> ids) { }

    private void UseActions(JsonElement message)
    {
        if (message.TryGetProperty("actions", out var actions)) ActionsChanged(actions.Clone());
    }

    private void UseProject(JsonElement message)
    {
        if (message.TryGetProperty("prefabs", out var prefabs)) PrefabsChanged(prefabs);
        if (message.TryGetProperty("data", out var data)) DataChanged(data);
        if (message.TryGetProperty("layers", out var layers) && layers.ValueKind == JsonValueKind.Object) LayersChanged(layers);
    }

    /// <summary>Префабы, открытые в редакторе.</summary>
    protected virtual void PrefabsChanged(JsonElement prefabs) { }

    /// <summary>Файлы .pgdata, открытые в редакторе.</summary>
    protected virtual void DataChanged(JsonElement files) { }

    /// <summary>Слои проекта.</summary>
    protected virtual void LayersChanged(JsonElement layers) { }

    /// <summary>Изменились действия на вкладке «Управление».</summary>
    protected virtual void ActionsChanged(JsonElement actions) { }

    /// <summary>Клавиатура и мышь из окна редактора.</summary>
    protected virtual void InputChanged(JsonElement state) { }

    /// <summary>Редактор показывает, что нажато в игре.</summary>
    protected virtual void WatchInput(bool on) { }

    private void EditClips(JsonElement message)
    {
        if (message.TryGetProperty("clips", out var all))
            foreach (var clip in all.EnumerateObject()) Assets.EditClip(clip.Name, clip.Value);
    }

    private void EditControllers(JsonElement message)
    {
        if (message.TryGetProperty("controllers", out var all))
            foreach (var one in all.EnumerateObject()) Assets.EditController(one.Name, one.Value);
        ControllersChanged();
    }

    protected virtual void ControllersChanged() { }

    protected virtual void Solo(string id) { }

    /// <summary>Редактор хочет видеть, что делает аниматор этого объекта.</summary>
    protected virtual void Watch(string id) { }

    /// <summary>Показать объект в какой-то момент анимации.</summary>
    protected virtual void Preview(ComponentReader request) { }

    /// <summary>Рассказать редактору о клипе: длина и что в нём движется.</summary>
    private void TellClip(ComponentReader request)
    {
        var name = request.Text("name", "");
        var clip = Assets.Clip(name);
        var joints = Assets.Model(request.Text("model", ""))?.Poses?.Joints ?? [];
        messages.Send(new
        {
            type = "clip", name, found = clip is not null, length = clip?.Length ?? 0, loop = clip?.Loop ?? false, joints,
            tracks = clip?.Tracks.Select(t => t.Path.Split('/')[^1]).Concat(clip.Shapes.Keys) ?? [],
        });
    }

    private void EditModels(JsonElement message)
    {
        if (message.TryGetProperty("models", out var all))
            foreach (var model in all.EnumerateObject()) Assets.EditModel(model.Name, model.Value);
    }

    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    private LiveLight live = null!;
    private SceneBaker? liveBaker;
    private readonly List<BakeLamp> lamps = [];
    private double sceneChanged = double.NegativeInfinity;
    private int building;

    private const double Calm = .4;             // секунд тишины, прежде чем заново разложить сцену на кубики

    /// <summary>Живой отражённый свет. Кубики пересчитываются в стороне, когда сцену перестали менять; лампы — каждый кадр.</summary>
    private void FollowLight()
    {
        if (baked.Realtime is not { } box || !Quality.Now.LiveLight) return;
        var baker = liveBaker ??= new SceneBaker(SceneView, Assets, lands);
        baker.Lamps(lamps);
        live.Light(lamps);
        double now = clock.Elapsed.TotalSeconds;
        if (baked.Changed) sceneChanged = now - Calm;
        baked.Changed = false;
        if (double.IsNegativeInfinity(sceneChanged) || now - sceneChanged < Calm || Interlocked.Exchange(ref building, 1) == 1) return;
        sceneChanged = double.NegativeInfinity;
        var c = box.Settings;
        var grid = SceneBaker.GridOf(box.Entity, c, 60_000);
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

    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> finished = new();

    private CancellationTokenSource? baking;

    /// <summary>Запечь свет: сцена собирается сейчас, лучи считаются в стороне и рисовать не мешают.</summary>
    private void Bake(ComponentReader request)
    {
        baking?.Cancel();
        var (id, file) = (request.Text("id", ""), request.Text("file", ""));
        if (!request.Bool("on", true) || Assets.Folder is not { } folder || !SceneView.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue("LightProbes", out var json)) return;
        var c = new ComponentReader(json);
        var grid = SceneBaker.GridOf(SceneView.Find(id)!, c, 200_000);       // больше — считать полдня
        var scene = new SceneBaker(SceneView, Assets, lands).Collect();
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

    private PG.Rendering.Animation.Occlusion? occlusion;

    /// <summary>Настройки проекта: качество картинки.</summary>
    private void UseSettings(JsonElement message)
    {
        if (!message.TryGetProperty("settings", out var all) || all.ValueKind != JsonValueKind.Object || !all.TryGetProperty("Quality", out var values)) return;
        var quality = Quality.Read(new ComponentReader(values));
        if (quality == Quality.Now) return;
        Quality.Now = quality;
        if (occlusion is not null) occlusion.Enabled = HidesBehindWalls && quality.HideBehindWalls;
        if (!quality.LiveLight && baked.Realtime is not null)
        {
            live.Stop();
            probes.Clear();
        }
        baked.Changed = true;
        foreach (var component in (string[])["Light", "Grass", "ParticleSystem"]) SceneView.Refresh(component);
        SceneView.ShowWorld();
    }

    /// <summary>Нарисовать интерфейс поверх готовой картинки.</summary>
    protected virtual void DrawInterface(Texture target) { }

    /// <summary>Файлы проекта могли измениться.</summary>
    protected virtual void FilesChanged() { }

    private void EditGraphs(JsonElement message)
    {
        if (message.TryGetProperty("shaders", out var all) && all.ValueKind == JsonValueKind.Object)
            foreach (var graph in all.EnumerateObject()) Assets.EditGraph(graph.Name, graph.Value);
    }

    private void EditMaterials(JsonElement message)
    {
        mirrors?.Forget();
        if (message.TryGetProperty("materials", out var all))
            foreach (var material in all.EnumerateObject()) Assets.Edit(material.Name, material.Value);
    }

    private void Resize(ComponentReader request)
    {
        int width = Math.Clamp((int)request.Float("width", 1280), 16, MaxSize);
        int height = Math.Clamp((int)request.Float("height", 720), 16, MaxSize);
        var back = GraphicsDevice.Presenter.BackBuffer;
        if (back.Width == width && back.Height == height) return;
        GraphicsDeviceManager.PreferredBackBufferWidth = width;
        GraphicsDeviceManager.PreferredBackBufferHeight = height;
        GraphicsDeviceManager.ApplyChanges();
    }

    /// <summary>Собрать всё, что превращает сцену в картинку: камеру, свет, эффекты.</summary>
    private void SetupDrawing()
    {
        var compositor = SceneSystem.GraphicsCompositor = GraphicsCompositorHelper.CreateDefault(true);
        var occlusion = PG.Rendering.Animation.GpuAnimationFeature.AddTo(compositor, probes, live);
        this.occlusion = occlusion;
        occlusion.Enabled = HidesBehindWalls && Quality.Now.HideBehindWalls;
        var gizmos = new GizmoLayer(GraphicsDevice);
        gizmos.AddTo(compositor);
        var forward = (ForwardRenderer)compositor.SingleView;
        forward.PostEffects = new PG.Rendering.Animation.DepthKeepingEffects((Stride.Rendering.Images.PostProcessingEffects)forward.PostEffects, occlusion, Assets.Materials.Screen, gizmos);
        foreach (var feature in compositor.RenderFeatures.OfType<PG.Rendering.Animation.IndirectMeshFeature>()) feature.Screen = Assets.Materials.Screen;
        shadows = UseCalmShadows(compositor);
        mirrors = new PG.Rendering.Mirrors.Mirrors(GraphicsDevice, Scene, SceneView, Assets, compositor, forward, occlusion, shadows, gizmos);
        forward.LightShafts = new Stride.Rendering.Images.LightShafts();
        Camera.Slot = compositor.Cameras[0].ToSlotId();
        SceneView.UseWorldViews(
        [
            new FogView(((PG.Rendering.Animation.DepthKeepingEffects)forward.PostEffects).Inner),
            new PostProcessingView(forward),
            new LampShadowLimit(Scene),
        ]);
    }

    /// <summary>Тени считаем не каждый кадр.</summary>
    private static PG.Rendering.Shadows.CalmShadows UseCalmShadows(GraphicsCompositor compositor)
    {
        PG.Rendering.Shadows.CalmShadows? calm = null;
        foreach (var lighting in compositor.RenderFeatures.OfType<Stride.Rendering.MeshRenderFeature>().SelectMany(f => f.RenderFeatures).OfType<Stride.Rendering.Lights.ForwardLightingRenderFeature>())
            if (lighting.ShadowMapRenderer is Stride.Rendering.Shadows.ShadowMapRenderer usual) lighting.ShadowMapRenderer = calm = new(usual);
        return calm ?? throw new InvalidOperationException("no shadow renderer");
    }

    /// <summary>Сколько объектов в игре.</summary>
    protected virtual int ObjectCount => SceneView.Records.All.Count;

    private void TellProfile()
    {
        Profiler.Finish();
        if (!Profiler.On || Profiler.Count < ProfileEvery) return;
        var report = Profiler.Take();
        messages.Send(new
        {
            type = "profile", frames = report.Frames, parts = report.Parts, garbage = report.Garbage, heap = GC.GetTotalMemory(false), memory = Environment.WorkingSet,
            collections = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) }, objects = ObjectCount,
            draws = GraphicsDevice.FrameDrawCalls, triangles = GraphicsDevice.FrameTriangleCount / 3,      // Stride считает вершины
            buffers = (long)GraphicsDevice.BuffersMemory, textures = (long)GraphicsDevice.TextureMemory,
        });
    }

    private const int ShotAt = 150;
    private int shown;

    /// <summary>Снимок окна для проверок: сырые точки, в имени файла — размер и формат.</summary>
    private void Shoot(Texture back, string file)
    {
        using var copy = back.ToStaging();
        GraphicsContext.CommandList.Copy(back, copy);
        File.WriteAllBytes($"{file}.{back.Width}x{back.Height}.{back.Format}", copy.GetData<byte>(GraphicsContext.CommandList));
        GraphicsContext.CommandList.ResourceBarrierTransition(back, BarrierLayout.RenderTarget);
    }

    protected override void EndDraw(bool present)
    {
        Profiler.End("draw", drawing);
        long start = Profiler.Start();
        var back = GraphicsDevice.Presenter.BackBuffer;
        DrawInterface(back);
        if (memory is null)
        {
            // собранная игра: картинку показывает её собственное окно
            if (++shown == ShotAt && Environment.GetEnvironmentVariable("PG_SHOT") is { Length: > 0 } file) Shoot(back, file);
            base.EndDraw(present);
            return;
        }
        if (staging[0] is not { } old || old.Width != back.Width || old.Height != back.Height)
        {
            for (int i = 0; i < staging.Length; i++)
            {
                staging[i]?.Dispose();
                staging[i] = back.ToStaging();
            }
            copied = 0;
        }
        GraphicsContext.CommandList.Copy(back, staging[copied % staging.Length]!);
        copied++;
        // идёт игра: отдаём прошлый кадр, он уже готов. Ждать нынешний — стоять, пока видеокарта не доделает
        var ready = staging[(Streams && copied > 1 ? copied : copied - 1) % staging.Length]!;
        var mapped = GraphicsContext.CommandList.MapSubResource(ready, 0, MapMode.Read);
        long offset = memory.Write(mapped.DataBox.DataPointer, mapped.DataBox.RowPitch, back.Width * 4, back.Height);
        GraphicsContext.CommandList.UnmapSubResource(mapped);
        Profiler.End("gpu", start);
        TellProfile();
        messages.Send(new { type = "frame", width = back.Width, height = back.Height, offset });
        base.EndDraw(present);
    }
}
