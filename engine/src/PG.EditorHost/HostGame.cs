using Stride.Rendering;
using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Games;
using Stride.Graphics;
using Scene = Stride.Engine.Scene;

namespace PG.EditorHost;

/// <summary>
/// Общее для редактора и игры: слушает редактор и рисует кадр, когда попросят.
/// Что делать по просьбе — Commands, рисование — SceneDrawing, отправка картинки — FrameSender.
/// </summary>
public abstract class HostGame(Messages messages, FrameMemory? memory) : Game
{
    private const int MaxSize = 4096, ProfileEvery = 12;
    /// <summary>Из чего состоит сообщение reset, по порядку: каждая часть — то же, что отдельное сообщение.</summary>
    private static readonly string[] Parts = ["shaders", "vfx", "materials", "models", "textures", "clips", "controllers", "actions", "prefabs", "mixer"];

    private readonly Commands commands = new();
    private StageLight stage => field ??= new(() => SceneView);
    private ThumbnailMaker thumbnails => field ??= new(() => Assets, messages);
    private readonly FrameSender? sender = memory is null ? null : new FrameSender(memory, messages);
    private SceneDrawing drawing = null!;         // появится в BeginRun: первый кадр Stride готовит раньше
    private long drawStarted;
    private bool asked;                 // редактор попросил кадр

    protected Messages Messages => messages;
    protected Profiler Profiler { get; } = new();
    protected Scene Scene { get; private set; } = null!;
    protected AssetLibrary Assets { get; private set; } = null!;
    protected SceneView SceneView => drawing.View;
    protected ModelBatches Batches => drawing.Batches;
    protected ParticleView ParticleSystems => drawing.Particles;

    protected VfxView Effects => drawing.Effects;
    protected SceneDrawing Drawing => drawing;
    protected CameraComponent Camera { get; } = new() { NearClipPlane = .1f, FarClipPlane = 3000f, UseCustomViewMatrix = true };

    /// <summary>Как называется сцена, открытая в редакторе.</summary>
    protected string SceneName { get; private set; } = "";

    /// <summary>На каком языке показывать игру; пусто — на языке игрока.</summary>
    protected string Language { get; private set; } = "";

    // --- решает наследник ---------------------------------------------------------------------------
    /// <summary>Редактор просит кадр: подготовить камеру и мир.</summary>
    protected abstract void Prepare(ComponentReader request);

    /// <summary>Какие ещё просьбы редактора понимает эта программа.</summary>
    protected abstract void Listen(Commands to);

    /// <summary>Сцена загружена целиком.</summary>
    protected virtual void SceneLoaded() { }

    /// <summary>В редакторе изменили объекты.</summary>
    protected virtual void SceneChanged(IEnumerable<string> ids) { }

    /// <summary>Нарисовать интерфейс поверх готовой картинки.</summary>
    protected virtual void DrawInterface(Texture target) { }

    /// <summary>Правки в редакторе касаются и нас.</summary>
    protected virtual bool FollowsEditor => true;

    /// <summary>В сцене сейчас кто-то движется сам: идёт игра.</summary>
    protected virtual bool Alive => false;

    /// <summary>Сколько звуков Timeline звучит в редакторе.</summary>
    protected virtual int TimelineSounds => 0;

    /// <summary>Кадры идут один за другим, и можно отдать прошлый. Иначе кадр может оказаться последним: нужен самый свежий.</summary>
    protected virtual bool Streams => false;

    /// <summary>Не рисовать тех, кто за стеной. Спрятанный появляется на кадр позже, поэтому в редакторе, где кадры редки, нельзя.</summary>
    protected virtual bool HidesBehindWalls => false;

    /// <summary>Модели и материалы, которые держит код игры.</summary>
    protected virtual IEnumerable<(string Model, string Material)> ModelsInCode => [];

    /// <summary>Сколько времени прошло для частиц с прошлого кадра.</summary>
    protected virtual float Passed() => Clock.Delta;

    /// <summary>Время сцены: частицы и Time шейдеров. Пауза — кнопкой над «Сценой».</summary>
    protected SceneTime Clock { get; } = new();

    // --- начало -------------------------------------------------------------------------------------
    /// <summary>
    /// Direct3D: шейдерам нужен 11-й уровень (отбор деревьев пишет в два буфера сразу), а Stride без своих настроек проекта просит
    /// десятый — и компилятор Microsoft отказывался: игра падала, не показав ничего (11.12). Vulkan уровней не знает.
    /// </summary>
    protected override void PrepareContext()
    {
        base.PrepareContext();
        if (Stride.Graphics.GraphicsDevice.Platform == GraphicsPlatform.Vulkan) return;
        GraphicsDeviceManager.PreferredGraphicsProfile = [GraphicsProfile.Level_11_1, GraphicsProfile.Level_11_0];
        GraphicsDeviceManager.ShaderProfile = GraphicsProfile.Level_11_0;
    }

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
        Assets = new AssetLibrary(GraphicsDevice, new Materials(GraphicsDevice, shaders));
        Assets.ModelLoaded += TellModel;
        drawing = new SceneDrawing(GraphicsDevice, Scene, Assets, messages, HidesBehindWalls);
        PG.Settings.PlayerOptions.QualityChanged += UsePlayerQuality;
        SceneSystem.GraphicsCompositor = drawing.Compositor;
        PG.Rendering.GpuParts.Living = () => SceneSystem.GraphicsCompositor;
        Camera.Slot = drawing.Compositor.Cameras[0].ToSlotId();
        ListenAlways();
        Listen(commands);
        messages.Send(new { type = "ready", device = GraphicsDevice.Adapter.Description });
    }

    /// <summary>Размер модели и её скелет: какого он типа и какие цепочки нашлись сами (карточка Rig и настройки модели).</summary>
    private void TellModel(string name, LoadedModel model)
    {
        var rig = model.Poses?.Rig;
        messages.Send(new
        {
            type = "model", name,
            min = new[] { model.Min.X, model.Min.Y, model.Min.Z },
            max = new[] { model.Max.X, model.Max.Y, model.Max.Z },
            rig = rig is null ? null : new { kind = rig.Kind, chains = rig.Map.Of.ToDictionary(p => p.Key, p => p.Value.Select(i => rig.Nodes[i].Name).ToArray()) },
        });
    }

    private void ListenAlways()
    {
        commands.On("rig", m => { if (Assets.Model(new ComponentReader(m).Text("name", "")) is { } model) TellModel(new ComponentReader(m).Text("name", ""), model); });
        commands.On("reset", Reset);
        commands.On("stage_light", stage.Set);              // режим префаба: своё солнце и небо (Scene/StageLight.cs)
        commands.On("thumbnail", m => thumbnails.Make(m));   // превью модели или префаба для «Проекта» (Scene/ThumbnailMaker.cs)
        commands.On("change", Change);
        commands.On("settings", UseSettings);
        commands.On("bake", m => drawing.Light.Bake(new ComponentReader(m)));
        var navBaking = new NavBaking(SceneView, Assets, messages);
        commands.On("bake_nav", m => navBaking.Bake(new ComponentReader(m)));
        commands.On("refresh", _ => RefreshFiles());
        commands.On("profile", m =>
        {
            Profiler.Turn(new ComponentReader(m).Bool("on", true));
            gpuParts.Turn(Profiler.On);                 // и видеокарту: на Steam Deck упор бывает в неё
            garbageTypes.Turn(Profiler.On);             // и «кто сорит» (GarbageTypes.cs)
        });
        commands.On("frame", m => BeginFrame(new ComponentReader(m)));
        Clock.AddTo(commands, () => { drawing.Particles.RestartAll(); drawing.Effects.RestartAll(); });
        new AssetCommands(Assets, SceneView, drawing, messages).AddTo(commands);
        new BoneCommands(Assets, SceneView, messages).AddTo(commands);
    }

    // --- просьбы редактора ----------------------------------------------------------------------------
    protected override void Update(GameTime time)
    {
        asked = false;
        while (!asked) Hear(messages.Take());
        Assets.StepVideos(GraphicsContext.CommandList, (float)time.Elapsed.TotalSeconds);
        base.Update(time);
    }

    private void Hear(JsonElement? message)
    {
        if (message is not { } m)
        {
            Exit();
            asked = true;
            return;
        }
        try
        {
            commands.Run(m.GetProperty("type").GetString() ?? "", m);
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            Console.Error.WriteLine($"message failed: {e.Message}");
        }
    }

    private void Reset(JsonElement m)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var steps = new List<string>();
        void Note(string step) { steps.Add($"{step} {clock.ElapsedMilliseconds} ms"); clock.Restart(); }
        SceneView.Clear();
        UseSettings(m);
        if (m.TryGetProperty("project", out var project) && project.GetString() is { } folder)
        {
            Assets.Open(folder);
            ShaderCache.Use(Assets.Folder);
        }
        Note("open");
        SceneName = new ComponentReader(m).Text("scene", "");
        Language = new ComponentReader(m).Text("language", "");
        foreach (var part in Parts)
        {
            commands.Run(part, m);
            Note(part);
        }
        SceneView.ShowTimes = [];
        SceneView.Apply(m.GetProperty("entities"));
        Note("entities");
        var times = SceneView.ShowTimes;
        SceneView.ShowTimes = null;
        stage.AfterReset();
        Note("after reset");
        SceneLoaded();
        Note("loaded");
        // её 17.12: Play «бесконечно грузится» — на что уходит загрузка сцены, в журнал
        Console.Error.WriteLine($"reset models: load {PG.Rendering.Assets.LoadTimes.ModelMs} ms, of it simplify {PG.Rendering.Assets.LoadTimes.SimplifyMs} ms; pictures {PG.Rendering.Assets.TextureLoader.Loaded} in {PG.Rendering.Assets.TextureLoader.LoadMs} ms");
        Console.Error.WriteLine("reset: " + string.Join(", ", steps) + "; components: "
            + string.Join(", ", times.Where(t => t.Value >= 50).OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value} ms")));
    }

    private void Change(JsonElement m)
    {
        if (!FollowsEditor) return;
        long start = Profiler.Start();
        var again = new List<string>();
        var entities = LandBands.Whole(m.GetProperty("entities"), SceneView, again);      // земля приходит полосами
        if (again.Count > 0) messages.Send(new { type = "land_again", ids = again });
        SceneView.Apply(entities);
        Profiler.End("changes", start);            // правки из редактора: кисть земли шлёт их до 20 раз в секунду
        drawing.Light.SceneChanged();
        SceneChanged(entities.EnumerateObject().Select(e => e.Name));
    }

    /// <summary>Файлы проекта могли пересохранить в других программах.</summary>
    private void RefreshFiles()
    {
        drawing.Light.SceneChanged();
        if (!Assets.Refresh()) return;
        SceneView.Refresh("MeshRenderer");
        SceneView.Refresh("Terrain");
        SceneView.Refresh("Trees");
        SceneView.Refresh("Scatter");
        SceneView.Refresh("VisualEffect");
    }

    private JsonElement settings;
    private JsonElement projectQuality;

    /// <summary>Качество картинки: страница Quality проекта, поверх — что игрок выбрал в меню игры (PlayerOptions).</summary>
    private void UsePlayerQuality()
    {
        var merged = projectQuality.ValueKind == JsonValueKind.Object
            ? System.Text.Json.Nodes.JsonNode.Parse(projectQuality.GetRawText())!.AsObject()
            : new System.Text.Json.Nodes.JsonObject();
        foreach (var (field, value) in PG.Settings.PlayerOptions.Quality)
            merged[field] = System.Text.Json.JsonSerializer.SerializeToNode(value);
        // для замеров: PG_QUALITY='{"Antialiasing":"TAA"}' — сравнить качество, не трогая файл проекта
        if (Environment.GetEnvironmentVariable("PG_QUALITY") is { Length: > 0 } trial && System.Text.Json.Nodes.JsonNode.Parse(trial) is System.Text.Json.Nodes.JsonObject asked)
            foreach (var (field, value) in asked)
                merged[field] = value?.DeepClone();
        drawing.Use(Quality.Read(new ComponentReader(System.Text.Json.JsonSerializer.SerializeToElement(merged))));
    }

    /// <summary>Страница «Настроек» проекта (Quality, Splash…): то, что прислал редактор или лежит в сборке.</summary>
    protected ComponentReader ProjectSettings(string page) => new(new ComponentReader(settings).Json(page));

    private void UseSettings(JsonElement message)
    {
        if (message.TryGetProperty("settings", out var given) && given.ValueKind == JsonValueKind.Object)
            settings = given.Clone();
        if (message.TryGetProperty("settings", out var all) && all.ValueKind == JsonValueKind.Object && all.TryGetProperty("Quality", out var values))
        {
            projectQuality = values.Clone();
            UsePlayerQuality();
        }
        if (settings.ValueKind == JsonValueKind.Object) InputDefaults.Now = InputDefaults.Read(ProjectSettings("Input"));      // мёртвая зона, порог нажатия, время жестов
        if (settings.ValueKind == JsonValueKind.Object) UseGamePage(ProjectSettings("Game"));
    }

    /// <summary>Компания и версия игры (страница Game) — для надписей VersionText и кода игры.</summary>
    private static void UseGamePage(ComponentReader game)
    {
        PG.Application.Company = game.Text("Company", "");
        PG.Application.Version = game.Text("Version", "1.0");
    }

    /// <summary>Вернуть память, которая прежней сцене больше не нужна: модели, картинки, пачки.</summary>
    protected void CleanMemory()
    {
        Batches.Trim();
        Assets.Trim(SceneView.Records.All.Values, ModelsInCode);
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    }

    // --- кадр -------------------------------------------------------------------------------------------
    private int lane;       // какому окну кадр: 0 — «Сцене», 1 — Game

    private long frameAsked;
    private (int Width, int Height)? shown;          // окно на экране меньше картинки — прислать уменьшенную
    private RenderDrawContext? sendContext;

    private void BeginFrame(ComponentReader request)
    {
        frameAsked = Profiler.Start();
        lane = request.Text("view", "scene") == "game" ? 1 : 0;
        shown = request.Json("shown") is { ValueKind: System.Text.Json.JsonValueKind.Array } size && size.GetArrayLength() == 2
            ? (size[0].GetInt32(), size[1].GetInt32()) : null;
        Profiler.Begin();
        var first = FirstFrames.Start();
        Resize(request);
        first.Note("resize");
        Prepare(request);
        first.Note("prepare (world step)");
        long start = Profiler.Start();
        Clock.Step();
        drawing.Update(Camera, GraphicsDevice.Presenter.BackBuffer, Alive, Passed(), Clock.Now);
        first.Note("drawing.Update");
        Profiler.End("culling", start);
        drawStarted = Profiler.Start();
        asked = true;
    }

    private void Resize(ComponentReader request)
    {
        int width = Math.Clamp((int)request.Float("width", 1280), 16, MaxSize);
        int height = Math.Clamp((int)request.Float("height", 720), 16, MaxSize);
        ScreenSize(width, height);
        var back = GraphicsDevice.Presenter.BackBuffer;
        if (back.Width == width && back.Height == height) return;
        GraphicsDeviceManager.PreferredBackBufferWidth = width;
        GraphicsDeviceManager.PreferredBackBufferHeight = height;
        GraphicsDeviceManager.ApplyChanges();
    }

    /// <summary>Редактор попросил кадр такого размера.</summary>
    protected virtual void ScreenSize(int width, int height)
    {
    }

    protected override bool BeginDraw()
    {
        bool ready = base.BeginDraw();
        if (ready) drawing?.Marks.Upload(GraphicsContext.CommandList);
        if (ready) Assets?.CodePictures.Upload(GraphicsContext.CommandList);         // картинки из кода игры после Apply
        return ready;
    }

    protected override void EndDraw(bool present)
    {
        FirstFrames.Current.Note("draw (Stride: shaders, prepare, draw)");
        Profiler.End("draw", drawStarted);
        long start = Profiler.Start();
        var back = GraphicsDevice.Presenter.BackBuffer;
        DrawInterface(back);
        Freed.Collect(GraphicsDevice, GraphicsContext.CommandList);
        if (sender is null) WindowShot.Take(GraphicsContext.CommandList, back);      // собранная игра: картинку показывает её собственное окно
        else
        {
            sendContext ??= new RenderDrawContext(Services, RenderContext.GetShared(Services), GraphicsContext);
            sender.Send(GraphicsContext.CommandList, back, Streams, lane, shown, sendContext);
            Profiler.End("frame/asked-to-sent", frameAsked);      // вся работа кадра: от просьбы редактора до отправки картинки
            Profiler.End("gpu", start);
            TellProfile();
            sender.Tell(back);
        }
        base.EndDraw(present);
        FirstFrames.Current.Note("send");
        FirstFrames.Current.Done();
        Shown = true;
    }

    /// <summary>Хоть один кадр нарисован до конца: графический API работает.</summary>
    public bool Shown { get; private set; }

    private readonly PG.Rendering.GpuParts gpuParts = new();
    private readonly GarbageTypes garbageTypes = new();

    /// <summary>Сколько видов рисуется и сколько объектов в каждом: «Main 120, Shadow 300…» — кто лишний (её 16.12: «смотри на формулы»).</summary>
    private string ViewsLine()
    {
        if (SceneSystem.GraphicsCompositor?.RenderSystem is not { } render) return "";
        return string.Join(", ", render.Views.GroupBy(v => v.GetType().Name.Replace("RenderView", "") is { Length: > 0 } n ? n : "Main")
            .Select(g => $"{g.Key}×{g.Count()} {g.Sum(v => v.RenderObjects.Count)}"));
    }

    private void TellProfile()
    {
        gpuParts.Collect(Profiler.Add);
        Profiler.Finish();
        if (!Profiler.On || Profiler.Count < ProfileEvery) return;
        var report = Profiler.Take();
        messages.Send(new
        {
            type = "profile", frames = report.Frames, parts = report.Parts, garbage = report.Garbage, heap = GC.GetTotalMemory(false), memory = Environment.WorkingSet,
            collections = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) }, objects = SceneView.Records.All.Count,
            draws = GraphicsDevice.FrameDrawCalls, triangles = GraphicsDevice.FrameTriangleCount / 3,      // Stride считает вершины
            buffers = (long)GraphicsDevice.BuffersMemory, textures = (long)GraphicsDevice.TextureMemory, sounds = TimelineSounds,
            garbage_types = garbageTypes.Take(),
            // чего в спокойной игре быть не должно: пересборка света, досчёт точек света, сколько объектов в рисовании
            light = new { remakes = Interlocked.Exchange(ref ClusterLight.Remakes, 0), portions = Interlocked.Exchange(ref ClusterLight.Portions, 0), remaking = ClusterLight.RemakingNow, restarts = Interlocked.Exchange(ref ClusterLight.Restarts, 0) },
            views = PG.Rendering.ProbeLightFeature.Views,
            occlusion = drawing.TakeOcclusion(),
            land_rebuilds = Interlocked.Exchange(ref PG.Rendering.Views.TerrainView.Rebuilds, 0),
            render_objects = SceneSystem.SceneInstance?.VisibilityGroups.Sum(g => g.RenderObjects.Count) ?? 0,
        });
    }
}
