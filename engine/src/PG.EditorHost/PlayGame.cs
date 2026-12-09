using System.Diagnostics;
using System.Text.Json;
using PG.Core;
using PG.Rendering;
using Stride.Core.Mathematics;

namespace PG.EditorHost;

/// <summary>Окно «Игра»: работают системы и физика, смотрим из камеры сцены. preview — мир стоит, виден только кадр.</summary>
public sealed partial class PlayGame(Messages messages, FrameMemory? memory, GameCode code, bool preview) : HostGame(messages, memory)
{
    private const float PausedStep = 1f / 60f;
    private const float LongestStep = .1f;      // после зависания мир не прыгает далеко вперёд
    private readonly Stopwatch clock = new();
    private readonly PlayInput input = new(messages);
    private World? world;
    private ScenePhysics? physics;
    private SceneAnimators? animators;
    private PlayInstances? instances;
    private PlayRenderer? renderer;
    private Timeline.PlayTimelines? timelines;
    private PlayUi? ui;
    private PG.Rendering.Interface.UiRenderer? uiRenderer;
    private bool uiBusy, cursorFree;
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

    protected override void SceneLoaded()
    {
        world?.Dispose();
        world = World.Current = new World(code);
        world.Failed += (system, e) => Messages.Send(new { type = "error", text = $"{system}: {e.Message}\n{UserLines(e)}" });
        world.Destroyed += Gone;
        world.Spawning += Appear;
        Application.Quitting -= TellQuit;
        Application.Quitting += TellQuit;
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
        foreach (var id in SceneView.Records.All.Keys) ScenePhysics.MeasureCharacter(world, SceneView, id);
        placing = new PlayPlacing(world, SceneView);
        scenes.Start(SceneName);
        Time.Scale = 1;                 // прошлый запуск мог оставить игру замедленной
        physics = null;
        sound?.Dispose();
        sound = null;
        nav?.Dispose();
        nav = null;
        (lands, tracks) = (null, null);
        if (!preview)
        {
            nav = new PlayNav(world, SceneView);
            _ = new PlayParticles(world, SceneView, ParticleSystems);
            _ = new PlayVfx(world, SceneView, Drawing.Effects);
            sound = new PlaySound(world, SceneView, Assets, Messages) { Muted = muted, Watched = metered };
            sound.UseMixer(mixer);
            physics = new ScenePhysics(world, SceneView);
            physics.Start();
            lands = new PlayLands(world, Drawing, physics, nav.Changed);
            nav.Dug = lands.HeightsOf;
            tracks = new PlayTracks(world, Drawing.Marks, Drawing.Lands);
        }
        var fields = new FieldAnimation(SceneView, Assets.Materials.Animated, world);
        fields.Changed += component => camerasMoved |= component == "VirtualCamera";
        renderer = preview ? null : new PlayRenderer(world, fields);
        animators = new SceneAnimators(world, SceneView, Assets, preview ? null : code, fields);
        animators.Failed += (name, e) => Messages.Send(new { type = "error", text = $"{name}: {e.Message}\n{UserLines(e)}" });
        if (!preview) animators.Problem += (key, file) => Messages.Send(new { type = "error", key, text = file });
        animators.Load();
        instances?.Clear();
        instances = new PlayInstances(world, Batches, Assets, name => Messages.Send(new { type = "error", key = "play.no_model", text = name }));
        languages = new PlayLanguages(SceneView);
        languages.Load(Assets.Folder, Language);
        uiRenderer ??= new PG.Rendering.Interface.UiRenderer(GraphicsDevice, EffectSystem, Assets.Picture);
        Ui.CursorFree = false;
        world.Pages = ui = new PlayUi(world, SceneView, Assets, uiRenderer, name => Messages.Send(new { type = "error", key = "play.no_page", text = name }));
        timelines = preview ? null : new Timeline.PlayTimelines(world, SceneView, Assets,
        [
            new Timeline.AnimationTrackPlayer(world, animators, Assets, fields), new Timeline.PropertyTrackPlayer(fields), new Timeline.AudioTrackPlayer(world, SceneView),
            new Timeline.TextTrackPlayer(ui), new Timeline.EffectTrackPlayer(world), new Timeline.TweenTrackPlayer(world), new Timeline.ActivationTrackPlayer(),
            new Timeline.SignalTrackPlayer(world),
        ]);
        cameras = new PlayCameras(world, SceneView, Camera) { Solo = solo };
        if (!cameras.Any && !preview && !Characters.Any(world)) Messages.Send(new { type = "error", key = "play.no_camera" });
        clock.Restart();
    }

    protected override void SceneChanged(IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            world?.Put(id, SceneView.Records.IsActive(id) ? SceneView.Records.All.GetValueOrDefault(id) : null);
            if (world is not null) ScenePhysics.MeasureCharacter(world, SceneView, id);
            physics?.Update(id);
            animators?.Update(id);
        }
        lands?.Changed();
        nav?.Changed();
        cameras?.Find();
    }

    private PlaySpawner Spawner => spawner ??= new PlaySpawner(() => Assets.Folder, Messages);

    private void TellQuit() => Messages.Send(new { type = "quit" });

    protected override void DrawInterface(Stride.Graphics.Texture target) => ui?.Draw(GraphicsContext, target);

    /// <summary>Редактору надо знать, чья сейчас мышь: интерфейса или героя.</summary>
    private void TellCursor()
    {
        bool over = ui?.MouseOver ?? false;
        input.MouseTaken = over;
        input.KeysTaken = ui?.Typing ?? false;
        if (preview || (over == uiBusy && Ui.CursorFree == cursorFree)) return;
        (uiBusy, cursorFree) = (over, Ui.CursorFree);
        Messages.Send(new { type = "cursor", over, free = cursorFree });
    }

    protected override bool Alive => passed > 0;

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

    protected override void Prepare(ComponentReader request)
    {
        if (world is null) return;
        float delta = Math.Min((float)clock.Elapsed.TotalSeconds, LongestStep);
        clock.Restart();
        float camera = delta;           // в предпросмотре мир стоит, а камера плавно доезжает
        if (paused || preview) delta = oneStep ? PausedStep : 0f;
        if (paused && !preview) camera = delta;
        bool runs = !preview && (!paused || oneStep);
        float real = delta;
        if (runs) delta *= Time.Scale;          // Time.Scale из кода игры: замедление и пауза мира
        passed = runs || preview ? delta : 0;
        if (runs)
        {
            input.Begin();
            world.Step(delta, real);
            languages?.Step();
            long started = Profiler.Start();
            nav?.Step(delta);
            Profiler.End("navigation", started);
            scenes?.Step();
            lands?.Step();
            timelines?.Step(delta);
            renderer?.Step();
        }
        cameras?.Listen((float)GraphicsDevice.Presenter.BackBuffer.Width / GraphicsDevice.Presenter.BackBuffer.Height, !preview && !paused, real);
        if (!paused || preview) ui?.Step(runs ? real : passed);
        if (runs || paused) TellCursor();
        long start = Profiler.Start();
        animators?.Step(delta);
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
        cameras?.Look(camera);
        if (runs) tracks?.Step(Matrix.Invert(Camera.ViewMatrix).TranslationVector.ToNumerics(), delta, SceneView.Records.First("Terrain")?.Float("TracksFade", 0) ?? 0);
        start = Profiler.Start();
        sound?.Step(Camera.ViewMatrix, cameras?.Listener(), Math.Max(delta, 0), runs);
        Profiler.End("sound", start);
        Profiler.End("cameras", start);
    }

    private string watched = "";
    private int quiet;

    /// <summary>Окну «Аниматор» хватает десятка сообщений в секунду.</summary>
    private void TellWatched()
    {
        if (watched.Length == 0 || ++quiet < 8 || animators?.Watch(watched) is not { } player) return;
        quiet = 0;
        Messages.Send(new
        {
            type = "animator", id = watched, values = player.Values,
            layers = Enumerable.Range(0, player.Controller.Layers.Count).Select(i => new { state = player.StateOf(i), next = player.NextOf(i), progress = player.ProgressOf(i) }),
        });
    }

    /// <summary>Из всей трассы — только строки из файлов игры.</summary>
    private static string UserLines(Exception e) =>
        string.Join('\n', (e.ToString().Split('\n')).Where(line => line.Contains(".cs:line") && !line.Contains("PG.Generated")).Take(3).Select(l => l.Trim()));

    protected override void Destroy()
    {
        world?.Dispose();
        sound?.Dispose();
        nav?.Dispose();
        input.Dispose();
        base.Destroy();
    }
}
