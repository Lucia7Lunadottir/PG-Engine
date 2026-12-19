using System.Diagnostics;
using System.Text.Json;
using PG.Core;
using PG.Rendering;
using Stride.Core.Mathematics;

namespace PG.EditorHost;

/// <summary>
/// Мир игры. Идёт игра — работают системы и физика, смотрим из камеры сцены. preview — режим редактирования: мир стоит, код игры не работает,
/// и этот же мир показывают оба окна редактора: «Сцена» (камера редактора, EditorView) и Game (камера игры и интерфейс).
/// </summary>
public sealed partial class PlayGame(Messages messages, FrameMemory? memory, GameCode code, bool preview) : HostGame(messages, memory)
{
    private const float PausedStep = 1f / 60f;
    private const float LongestStep = .1f;      // после зависания мир не прыгает далеко вперёд
    private readonly Stopwatch clock = new();
    private readonly PlayInput input = new(messages);
    private readonly BackGuard back = new();
    private World? world;
    private ScenePhysics? physics;
    private SceneAnimators? animators;
    private PlayInstances? instances;
    private PlayRenderer? renderer;
    private Timeline.PlayTimelines? timelines;
    private PlayUi? ui;
    private PG.Rendering.Interface.UiRenderer? uiRenderer;
    private PlayStoryboard? storyboard;
    private PlaySprites? sprites;
    private bool uiBusy, cursorFree, heroHere;
    private float passed;

    protected override float Passed() => passed;

    protected override IEnumerable<(string Model, string Material)> ModelsInCode => instances?.Used ?? [];

    private PlayPlacing? placing;
    private PlayScenes? scenes;
    private bool paused, oneStep;
    private JsonElement actions;
    private LayerSet layers = new([], []);
    private PlaySpawner? spawner;
    private PlayCameras? cameras;
    private string solo = "";           // камера, которую выделили в редакторе
    private EditorView? editor;
    private SceneTools.SceneToolHost? tools;     // ручки инструментов окна «Сцена» (только в режиме редактирования)
    private FieldAnimation? editorFields, sceneFields;
    private Timeline.EditTimeline? editTimeline;
    private PG.Sounds.PreviewSounds? previewSounds;
    private readonly Dictionary<string, bool> activeBefore = [];

    /// <summary>Звук окна Timeline в редакторе.</summary>
    private PG.Sounds.PreviewSounds PreviewSounds => previewSounds ??= new PG.Sounds.PreviewSounds(name =>
    {
        var files = new PG.Rendering.Assets.ProjectFiles();
        if (Assets.Folder is { } home) files.Open(home);
        return files.Find(name);
    }, Environment.GetEnvironmentVariable("PG_SILENT") == "1");

    /// <summary>Объект впервые показывает Timeline или клип: запомнить, включён ли он в сцене.</summary>
    private void Touch(string id)
    {
        if (SceneView.Records.All.TryGetValue(id, out var record)) activeBefore.TryAdd(id, record.Active);
    }

    /// <summary>Вернуть объект таким, какой он в сцене.</summary>
    private void PutBack(string id)
    {
        sceneFields?.Restore(id);
        world?.Reset(id);
        if (activeBefore.Remove(id, out bool active)) SetActive(id, active);
        animators?.Override(id, null);
        world?.Particles?.Play(id);          // в редакторе эффекты снова идут сами
        world?.Vfx?.Play(id);
    }
    private bool sceneView;             // этот кадр — для «Сцены»: камера редактора, без интерфейса

    protected override void SceneLoaded()
    {
        var loading = System.Diagnostics.Stopwatch.StartNew();
        var said = new List<string>();
        void Note(string step) { said.Add($"{step} {loading.ElapsedMilliseconds} ms"); loading.Restart(); }
        world?.Dispose();
        world = World.Current = new World(code);
        if (editor is not null) world.Selected = new HashSet<string>(editor.Selected);       // OnDrawGizmosSelected
        Note("world");
        LogicTrace.Enabled = true;                   // редактор подсвечивает сработавшие узлы «Логики»
        world.Failed += (system, e) => Messages.Send(new { type = "error", text = $"{system}: {e.Message}\n{UserLines(e)}" });
        world.Destroyed += Gone;
        world.Spawning += Appear;
        Application.Quitting -= TellQuit;
        Application.Quitting += TellQuit;
        PG.Settings.PlayerOptions.ScreenChanged -= TellScreen;
        PG.Settings.PlayerOptions.ScreenChanged += TellScreen;
        scenes = new PlayScenes(world, SceneView, Assets, Messages);
        world.SceneAsked += scenes.Ask;
        world.ActiveAsked += SetActive;
        scenes.Changed += SceneReplaced;
        scenes.Clean += CleanMemory;
        world.Profiler = Profiler;
        world.Layers = layers;
        world.Data.Read = Spawner.Find;
        world.Input.Load(actions);
        if (!preview) input.Start(world.Input, Assets.Folder);
        world.Load(SceneView.Records);
        Note("world.Load");
        foreach (var id in SceneView.Records.All.Keys) ScenePhysics.MeasureCharacter(world, SceneView, id);
        placing = new PlayPlacing(world, SceneView);
        scenes.Start(SceneName);
        Note("measure+placing+scenes");
        Time.Scale = 1;                 // прошлый запуск мог оставить игру замедленной
        physics = null;
        sound?.Dispose();
        sound = null;
        nav?.Dispose();
        nav = null;
        (lands, tracks) = (null, null);
        _ = new PlayParticles(world, SceneView, ParticleSystems, inGame: !preview);
        _ = new PlayVfx(world, SceneView, Drawing.Effects, inGame: !preview);
        if (!preview)
        {
            nav = new PlayNav(world, SceneView, Assets.Folder);
            Note("particles+vfx+nav");
            sound = new PlaySound(world, SceneView, Assets, Messages) { Muted = muted, Watched = metered };
            sound.UseMixer(mixer);
            physics = new ScenePhysics(world, SceneView);
            physics.Start();
            Note("sound+physics");
            lands = new PlayLands(world, Drawing, physics, nav.Changed);
            nav.Dug = lands.HeightsOf;
            tracks = new PlayTracks(world, Drawing.Marks, Drawing.Lands);
        }
        var fields = sceneFields = new FieldAnimation(SceneView, Assets.Materials.Animated, world);
        fields.Changed += component => camerasMoved |= component == "VirtualCamera";
        fields.MeshChanged += id => physics?.Update(id);       // меш из кода: по нему же ходят (Collider с Shape = Mesh)
        if (!preview) fields.Activated += SetActive;           // клип включает и выключает объект — только в игре
        if (!preview) fields.Switched += SwitchComponent;      // и отдельный компонент (галочка карточки)
        renderer = preview ? null : new PlayRenderer(world, fields, Assets.ReadPixels);
        animators = new SceneAnimators(world, SceneView, Assets, preview ? null : code, fields) { Ragdolls = physics is null ? null : new SceneRagdolls(world, physics) };
        animators.Failed += (name, e) => Messages.Send(new { type = "error", text = $"{name}: {e.Message}\n{UserLines(e)}" });
        if (!preview)
            animators.Problem += (key, file) => Messages.Send(new { type = "error", key, text = file });
        animators.Load();
        Note("lands+fields+animators");
        instances?.Clear();
        instances = new PlayInstances(world, Batches, Assets, name => Messages.Send(new { type = "error", key = "play.no_model", text = name }));
        languages = new PlayLanguages(SceneView);
        languages.Load(Assets.Folder, Language);
        Note("instances+languages");
        Console.Error.WriteLine("scene loaded: " + string.Join(", ", said));
        uiRenderer ??= new PG.Rendering.Interface.UiRenderer(GraphicsDevice, EffectSystem, Picture);
        Ui.CursorFree = false;
        DebugDraw.Enabled = true;                   // Debug.DrawLine и Gizmos из кода игры рисуются только в редакторе
        DebugDraw.Clear();
        if (!optionsFresh)                  // выбор игрока — на всю игру: смена сцены его не стирает
        {
            PG.Settings.PlayerOptions.Reset();
            PG.Settings.PlayerOptions.Restore();          // выбор игрока из прошлого запуска (Prefs уже открыты языками)
            optionsFresh = true;
        }
        world.Pages = ui = new PlayUi(world, SceneView, Assets, uiRenderer, name => Messages.Send(new { type = "error", key = "play.no_page", text = name }));
        StartSplash();
        StartVideo();
        ITimedSounds? Sounds() => preview ? PreviewSounds : world.Sound;
        var timelineFiles = new Timeline.TimelineLibrary(Assets, SceneView);
        Timeline.ITrackPlayer[] players = [];
        players =
        [
            new Timeline.SubTimelineTrackPlayer(timelineFiles, () => players),
            new Timeline.AnimationTrackPlayer(world, animators, Assets, fields, preview ? PutBack : null), new Timeline.PropertyTrackPlayer(fields), new Timeline.AudioTrackPlayer(Sounds, SceneView),
            new Timeline.TextTrackPlayer(ui), new Timeline.EffectTrackPlayer(world), new Timeline.TweenTrackPlayer(world), new Timeline.ActivationTrackPlayer(), new Timeline.CameraTrackPlayer(world),
            new Timeline.SignalTrackPlayer(world),
        ];
        timelines = preview ? null : new Timeline.PlayTimelines(world, SceneView, timelineFiles, players);
        editTimeline = preview ? new Timeline.EditTimeline(world, players, Touch, PutBack) : null;
        cameras = new PlayCameras(world, SceneView, Camera) { Solo = solo };
        storyboard = new PlayStoryboard(SceneView, ui, uiRenderer);
        sprites = new PlaySprites(world, SceneView, Drawing.Sprites);
        if (!cameras.Any && !preview && !Characters.Any(world))
            Messages.Send(new { type = "error", key = "play.no_camera" });
        clock.Restart();
    }

    protected override void SceneChanged(IEnumerable<string> ids)
    {
        long t = Profiler.Start();
        editor?.SceneChanged(ids);
        Profiler.End("changed/editor", t);
        t = Profiler.Start();
        foreach (var id in ids)
        {
            world?.Put(id, SceneView.Records.IsActive(id) ? SceneView.Records.All.GetValueOrDefault(id) : null);
            if (world is not null) ScenePhysics.MeasureCharacter(world, SceneView, id);
            physics?.Update(id);
            animators?.Update(id);
        }
        Profiler.End("changed/objects", t);
        t = Profiler.Start();
        lands?.Changed();
        nav?.Changed();
        cameras?.Find();
        Profiler.End("changed/lands", t);
    }

    private PlaySpawner Spawner => spawner ??= new PlaySpawner(() => Assets.Folder, Messages);

    private bool optionsFresh;

    private void TellQuit() => Messages.Send(new { type = "quit" });

    /// <summary>Окно Game: не развёрнуто, картинка такого размера — так и покажет меню настроек игры.</summary>
    protected override void ScreenSize(int width, int height)
    {
        if (!Built) PG.Settings.PlayerOptions.Assume(false, (width, height));      // в собранной игре режим знает само окно (PlayerScreen)
    }

    /// <summary>Игрок выбрал в меню разрешение или режим экрана: редактор рисует игру в нём и разворачивает окно Game (как Play Maximized).</summary>
    private void TellScreen()
    {
        var size = PG.Settings.PlayerOptions.Resolution;
        Messages.Send(new { type = "screen", width = size?.Width ?? 0, height = size?.Height ?? 0, fullscreen = PG.Settings.PlayerOptions.Fullscreen });
    }

    protected override void DrawInterface(Stride.Graphics.Texture target)
    {
        if (!sceneView) ui?.Draw(GraphicsContext, target);
        else tools?.Draw(GraphicsContext, target, GraphicsDevice, EffectSystem);
    }

    /// <summary>Редактору надо знать, чья сейчас мышь: интерфейса или героя.</summary>
    private void TellCursor()
    {
        bool over = ui?.MouseOver ?? false;
        input.MouseTaken = over;
        input.KeysTaken = ui?.Typing ?? false;
        bool hero = world is not null && Characters.Any(world);       // как в собранной игре (PlayerRun): герой есть и меню закрыто — мышь его
        if (preview || (over == uiBusy && Ui.CursorFree == cursorFree && hero == heroHere)) return;
        (uiBusy, cursorFree, heroHere) = (over, Ui.CursorFree, hero);
        Messages.Send(new { type = "cursor", over, free = cursorFree, hero });
    }

    protected override bool Alive => passed > 0 && !preview;

    protected override int TimelineSounds => previewSounds?.Playing ?? 0;

    protected override bool Streams => Alive && !preview;

    protected override bool HidesBehindWalls => !preview;

    private PlayNav? nav;
    private PlayLands? lands;
    private PlayTracks? tracks;
    private PlayLanguages? languages;
    private PlaySound? sound;
    private JsonElement mixer;
    private bool muted, metered;

    private bool camerasMoved;          // анимация поменяла поля камеры

    private DebugLinesView? debugLines;
    private Stride.Engine.Scene? debugLinesScene;

    /// <summary>Отрезки Debug.DrawLine и Gizmos: в «Сцене» всегда, в окне игры — если там включены гизмо.</summary>
    private void ShowDebugLines(ComponentReader request)
    {
        if (debugLinesScene != Scene)
        {
            debugLines?.Dispose();
            debugLines = new DebugLinesView(GraphicsDevice, Scene);
            debugLinesScene = Scene;
        }
        bool visible = sceneView || request.Bool("gizmos", true);
        debugLines!.Show(DebugDraw.Shown, visible, GraphicsContext.CommandList);
    }

    protected override void Prepare(ComponentReader request)
    {
        if (world is null) return;
        // и в игре «Сцена» смотрит в этот же мир (её 16.12: «два мира вместо одного»). Мир шагает по кадру любого окна:
        // шаг — по настоящему времени с прошлого кадра, так что игра не идёт быстрее, а со скрытым Game не стоит
        sceneView = EditorView.Wants(request);
        Drawing.EditorCamera = sceneView;
        if (sceneView) tools?.Look(request);
        float delta = Math.Min((float)clock.Elapsed.TotalSeconds, LongestStep), wall = delta;
        clock.Restart();
        float camera = delta;           // в предпросмотре мир стоит, а камера плавно доезжает
        if (LogicTrace.StopAsked)                       // «Логика» дошла до точки остановки — пауза, как по кнопке
        {
            LogicTrace.StopAsked = false;
            paused = true;
        }
        if (paused || preview) delta = oneStep ? PausedStep : 0f;
        if (paused && !preview) camera = delta;
        bool splashing = Splashing(wall);
        bool runs = !preview && (!paused || oneStep) && !splashing;
        float real = delta;
        if (runs) delta *= Time.Scale;          // Time.Scale из кода игры: замедление и пауза мира
        passed = runs ? delta : preview ? wall : 0;          // в редакторе частицы и VFX живут, а мир стоит
        if (runs)
        {
            input.Begin();
            back.Hide(world.Input.Now, ui?.TakesBack() == true);
            DebugDraw.BeginStep();
            world.Step(delta, real);
            world.DrawGizmos();
            back.Restore(world.Input.Now);
            FirstFrames.Current.Note("  world.Step");
            languages?.Step();
            long started = Profiler.Start();
            nav?.Step(delta);
            Profiler.End("navigation", started);
            scenes?.Step();
            lands?.Step();
            timelines?.Step(delta);
            renderer?.Step();
            FirstFrames.Current.Note("  nav..renderer");
        }
        var screen = GraphicsDevice.Presenter.BackBuffer;
        cameras?.Listen((float)screen.Width / screen.Height, !preview && !paused, real);
        if (cameras is not null) storyboard?.Step(cameras.Shown, new System.Numerics.Vector2(screen.Width, screen.Height));
        world.ViewPixels = new System.Numerics.Vector2(screen.Width, screen.Height);
        if (!paused || preview) ui?.Step(splashing ? wall : runs ? real : passed);
        if (runs) video?.Step(wall, input.NewPress());
        if (runs || paused) TellCursor();
        long start = Profiler.Start();
        FirstFrames.Current.Note("  cameras+ui");
        if (runs) animators?.Ragdolls?.Step();
        animators?.Step(delta);
        sprites?.Step(delta, runs);
        FirstFrames.Current.Note($"  animators (clips read {PG.Rendering.Assets.AssetLibrary.ClipMs} ms, baked {PG.Rendering.Animation.PoseBank.Baked} clips in {PG.Rendering.Animation.PoseBank.BakeMs} ms; match {PG.Rendering.Animation.PoseBank.MatchMs}, attach {SceneAnimators.AttachMs}, prepare {SceneAnimators.PrepareMs}, play {SceneAnimators.PlayMs})");
        if (camerasMoved) cameras?.Find();
        camerasMoved = false;
        Profiler.End("animation", start);
        TellWatched();
        oneStep = false;
        if (runs || paused) input.End();        // что нажимали на паузе, игру не касается
        start = Profiler.Start();
        placing!.Run();
        instances?.Step();
        Profiler.End("placing", start);
        start = Profiler.Start();
        if (editor?.Prepare(Camera, request, sceneView) == true) Messages.Send(new { type = "again" });
        if (preview)                    // режим редактирования: код игры стоит, а подсказки OnDrawGizmos рисуются
        {
            DebugDraw.BeginStep();
            world.DrawGizmos();
        }
        ShowDebugLines(request);
        if (preview) previewSounds?.Step(wall);
        if (!sceneView) cameras?.Look(camera);
        if (runs)
            tracks?.Step(Matrix.Invert(Camera.ViewMatrix).TranslationVector.ToNumerics(), delta, SceneView.Records.First("Terrain")?.Float("TracksFade", 0) ?? 0);
        start = Profiler.Start();
        if (!splashing) sound?.Step(Camera.ViewMatrix, cameras?.Listener(), Math.Max(delta, 0), runs);       // у заставки свои колонки
        Profiler.End("sound", start);
        Profiler.End("cameras", start);
    }

    private string watched = "";
    private int quiet;

    /// <summary>Окнам «Аниматор» и «Граф» хватает десятка сообщений в секунду.</summary>
    private void TellWatched()
    {
        if (watched.Length == 0 || ++quiet < 8) return;
        quiet = 0;
        TellBehaviour();
        if (animators?.Watch(watched) is not { } player) return;
        Messages.Send(new
        {
            type = "animator", id = watched, values = player.Values,
            layers = Enumerable.Range(0, player.Controller.Layers.Count).Select(i => new { state = player.StateOf(i), next = player.NextOf(i), progress = player.ProgressOf(i) }),
        });
    }

    /// <summary>«Поведение» выделенного объекта: какое состояние подсветить в окне графа.</summary>
    private void TellBehaviour()
    {
        if (world?.Find(watched) is not { IsNull: false } entity || !entity.HasComponent<Behaviour>()) return;
        ref readonly var behaviour = ref entity.GetComponent<Behaviour>();
        Messages.Send(new { type = "behaviour", id = watched, graph = behaviour.Brain.Path, node = behaviour.StateNode, state = behaviour.State });
    }

    /// <summary>Из всей трассы — только строки из файлов игры.</summary>
    private static string UserLines(Exception e) =>
        string.Join('\n', (e.ToString().Split('\n')).Where(line => line.Contains(".cs:line") && !line.Contains("PG.Generated")).Take(3).Select(l => l.Trim()));

    protected override void Destroy()
    {
        world?.Dispose();
        sound?.Dispose();
        previewSounds?.Dispose();
        splash?.Dispose();
        video?.Dispose();
        films?.Dispose();
        nav?.Dispose();
        input.Dispose();
        base.Destroy();
    }
}
