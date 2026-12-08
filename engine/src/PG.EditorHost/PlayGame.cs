using System.Diagnostics;
using System.Text.Json;
using PG.Cameras;
using PG.Core;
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
    private string? cameraId;
    private CameraDirector? director;
    private CameraWorld? cameras;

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
        physics = null;
        sound?.Dispose();
        sound = null;
        nav?.Dispose();
        nav = null;
        if (!preview)
        {
            nav = new PlayNav(world, SceneView);
            _ = new PlayParticles(world, SceneView, ParticleSystems);
            sound = new PlaySound(world, SceneView, Assets, Messages) { Muted = muted, Watched = metered };
            sound.UseMixer(mixer);
            physics = new ScenePhysics(world, SceneView);
            physics.Start();
        }
        var fields = new FieldAnimation(SceneView, Assets.Materials.Animated, world);
        fields.Changed += component => camerasMoved |= component == "VirtualCamera";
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
        FindCamera();
        if (cameraId is null && !preview && !Characters.Any(world)) Messages.Send(new { type = "error", key = "play.no_camera" });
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
        nav?.Changed();
        FindCamera();
    }

    private PlaySpawner Spawner => spawner ??= new PlaySpawner(() => Assets.Folder, Messages);

    protected override void PrefabsChanged(JsonElement prefabs) => Spawner.Use(prefabs);

    protected override void DataChanged(JsonElement files)
    {
        Spawner.Use(files);
        if (world is not null && files.ValueKind == JsonValueKind.Object)
            foreach (var file in files.EnumerateObject()) world.Data.Change(file.Name, file.Value.Clone());
    }

    protected override void LayersChanged(JsonElement json)
    {
        IEnumerable<string[]> Pairs(string name) => json.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Array).Select(p => p.EnumerateArray().Select(x => x.ToString()).ToArray()) : [];
        var names = json.TryGetProperty("layers", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().Select(x => x.ToString()) : [];
        layers = new LayerSet(names, Pairs("ignore").Where(p => p.Length == 2).Select(p => (p[0], p[1])));
        if (world is not null) world.Layers = layers;
    }

    protected override void ActionsChanged(JsonElement list)
    {
        actions = list;
        world?.Input.Load(list);
    }

    protected override void InputChanged(JsonElement state)
    {
        input.Hear(state);
        var c = new ComponentReader(state);
        if (!float.IsNaN(c.Float("x", float.NaN))) ui?.Mouse(new System.Numerics.Vector2(c.Float("x", 0), c.Float("y", 0)), input.Holds("Mouse/Left"));
        else ui?.Mouse(null, false);
        var keys = state.TryGetProperty("typed", out var typed) && typed.ValueKind == JsonValueKind.Array ? typed.EnumerateArray().Select(k => k.ToString()) : [];
        ui?.Keyboard(c.Float("wheel", 0), c.Text("text", ""), keys);
    }

    private void TellQuit() => Messages.Send(new { type = "quit" });

    protected override void FilesChanged()
    {
        languages?.Reload();
        ui?.Reload();
    }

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

    protected override void WatchInput(bool on) => input.Watch(on);

    protected override bool Alive => passed > 0;

    protected override bool Streams => Alive && !preview;

    protected override bool HidesBehindWalls => !preview;

    protected override void Paused(bool on) => paused = on;

    protected override void Step() => oneStep = true;

    /// <summary>Кто слушает: герой, если камера следит за ним. В катсцене камера сама по себе — слушает она.</summary>
    private Friflo.Engine.ECS.Entity? Listens()
    {
        if (director?.Main is not { } main) return null;
        if (main.Id == HeroCamera.Id) return Characters.Hero(world!);
        return world!.Find(main.Follow) is { IsNull: false } target && target.HasComponent<Movement>() ? target : null;
    }

    private PlayNav? nav;
    private PlayLanguages? languages;
    private PlaySound? sound;
    private JsonElement mixer;
    private bool muted, metered;

    protected override void MixerChanged(JsonElement groups)
    {
        mixer = groups.Clone();
        sound?.UseMixer(mixer);
    }

    protected override void SoundChanged(ComponentReader c)
    {
        (muted, metered) = (c.Bool("muted", muted), c.Bool("meters", metered));
        if (sound is not null) (sound.Muted, sound.Watched) = (muted, metered);
    }

    private bool camerasMoved;          // анимация поменяла поля камеры

    private CameraDirector MakeDirector()
    {
        cameras = new CameraWorld(PlaceOf)
        {
            Widen = id => world?.Find(id) is { } target ? Characters.FieldOfViewShift(target) : 0,
            Children = ChildrenOf, Size = SizeOf, Sweep = SweepFrom,
            NameOf = id => SceneView.Records.All.TryGetValue(id, out var r) ? r.Name : "",
            StateOf = id => world?.Find(id) is { IsNull: false } e && e.HasComponent<Animator>() ? e.GetComponent<Animator>().State : "",
            IsClosed = id => SceneView.Records.All.TryGetValue(id, out var r) && r.Components.TryGetValue("CameraPath", out var rail) && new ComponentReader(rail).Bool("Closed", false),
            MemberRadius = id => SceneView.Records.All.TryGetValue(id, out var r) && r.Components.TryGetValue("TargetGroup", out var g) ? new ComponentReader(g).Float("MemberRadius", 1) : 1,
        };
        return new CameraDirector(cameras)
        {
            PriorityOf = (id, own) => world?.Find(id) is { IsNull: false } e && e.HasComponent<CameraControl>() ? e.GetComponent<CameraControl>().Priority : own,
        };
    }

    /// <summary>Игра стоит, а камеру выделили: показать, что видит именно она.</summary>
    protected override void Solo(string id)
    {
        if (preview && director is not null) director.Solo = id;
    }

    /// <summary>Сказать коду игры, какая камера снимает, а герою — куда она смотрит.</summary>
    private void TellCameras()
    {
        var main = director?.Main;
        var list = SceneView.Records.With("VirtualCamera");
        for (int i = 0; i < list.Count; i++)
        {
            var id = list[i].Key;
            if (world!.Find(id) is not { IsNull: false } entity || !entity.HasComponent<CameraControl>()) continue;
            ref var control = ref entity.GetComponent<CameraControl>();
            bool live = id == main?.Id;
            (control.JustStarted, control.IsLive) = (live && !control.IsLive, live);
        }
        world!.ViewYaw = main is null || main.Id == HeroCamera.Id ? null : lookYaw;
    }

    private float lookYaw;

    private void FindCamera()
    {
        var records = SceneView.Records;
        director ??= MakeDirector();
        cameras!.Groups = records.With("TargetGroup").Where(r => records.IsActive(r.Key)).Select(r => r.Key).ToHashSet();
        var managers = records.With("CameraManager").Where(r => records.IsActive(r.Key)).Select(r => CameraManager.Read(r.Key, new ComponentReader(r.Value.Components["CameraManager"]))).ToList();
        director.Use(records.With("VirtualCamera").Where(r => records.IsActive(r.Key))
            .Select(r => VirtualCamera.Read(r.Key, new ComponentReader(r.Value.Components["VirtualCamera"])) with { Manager = r.Value.Parent ?? "" }), managers);
        cameraId = records.All.Keys.FirstOrDefault(id => records.IsActive(id) && records.All[id].Components.ContainsKey("Camera"));
    }

    protected override void Prepare(ComponentReader request)
    {
        if (world is null) return;
        float delta = Math.Min((float)clock.Elapsed.TotalSeconds, LongestStep);
        clock.Restart();
        float camera = delta;           // в предпросмотре мир стоит, а камера плавно доезжает
        if (paused || preview) delta = oneStep ? PausedStep : 0f;
        if (paused && !preview) camera = delta;
        bool runs = !preview && (!paused || oneStep);
        passed = runs || preview ? delta : 0;
        if (runs)
        {
            input.Begin();
            world.Step(delta);
            languages?.Step();
            long started = Profiler.Start();
            nav?.Step(delta);
            Profiler.End("navigation", started);
            scenes?.Step();
        }
        if (cameras is not null)
        {
            cameras.Look = preview || paused ? default : LookInput(delta);
            cameras.Aspect = (float)GraphicsDevice.Presenter.BackBuffer.Width / GraphicsDevice.Presenter.BackBuffer.Height;
        }
        if (!paused || preview) ui?.Step(passed);
        if (runs || paused) TellCursor();
        long start = Profiler.Start();
        animators?.Step(delta);
        if (camerasMoved) FindCamera();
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
        LookThroughCamera(camera);
        start = Profiler.Start();
        sound?.Step(Camera.ViewMatrix, Listens(), Math.Max(delta, 0), runs);
        Profiler.End("sound", start);
        Profiler.End("cameras", start);
    }

    private string watched = "";
    private int quiet;

    protected override void Watch(string id) => watched = id;

    protected override void ControllersChanged()
    {
        foreach (var (id, _) in SceneView.Records.With(Animators.Name)) animators?.Update(id);
    }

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

    private IReadOnlyList<string> ChildrenOf(string id) =>
        SceneView.Records.All.Where(r => r.Value.Parent == id).OrderBy(r => r.Value.Order).Select(r => r.Key).ToList();

    private System.Numerics.Vector3? SizeOf(string id)
    {
        if (SceneView.Find(id) is not { } entity) return null;
        var box = SceneView.BoxOf(id) is { } b ? b.Extent * 2 : Vector3.One;
        var size = box * entity.Transform.Scale;
        return new(size.X, size.Y, size.Z);
    }

    private float SweepFrom(System.Numerics.Vector3 from, string self, System.Numerics.Vector3 way, float radius) =>
        world?.Physics?.Sweep(world.Find(self) ?? default, from, way, radius)?.Fraction ?? 1f;

    /// <summary>Мышь сообщает, на сколько сдвинулась, а стик — как сильно отклонён.</summary>
    private System.Numerics.Vector2 LookInput(float delta) =>
        world is null ? default : world.Input.Vector("Look") * (world.Input.Now.Device == DeviceKind.Keyboard ? 1f : 180f * delta);

    private Place? PlaceOf(string id)
    {
        if (SceneView.Find(id) is not { } entity || !SceneView.IsShown(entity)) return null;
        entity.Transform.UpdateWorldMatrix();
        entity.Transform.WorldMatrix.Decompose(out _, out Quaternion q, out var p);
        var turn = new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W);
        // у героя «вперёд» — туда, куда смотрит лицо, а не файл модели
        if (world?.Find(id) is { IsNull: false } hero && hero.HasComponent<CharacterBody>() && hero.GetComponent<CharacterBody>().Front is var front and not 0)
            turn *= System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, -front);
        return new Place(new(p.X, p.Y, p.Z), turn);
    }

    private void Look(in CameraPose pose)
    {
        Camera.VerticalFieldOfView = pose.FieldOfView;
        var rotation = new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W);
        Camera.ViewMatrix = Matrix.Invert(Matrix.RotationQuaternion(rotation) * Matrix.Translation(pose.Position.X, pose.Position.Y, pose.Position.Z));
    }

    private void LookThroughCamera(float delta)
    {
        world!.ViewYaw = null;
        if (cameraId is not null && SceneView.Records.All.TryGetValue(cameraId, out var brain) && brain.Components.TryGetValue("Camera", out var lens))
        {
            var about = new ComponentReader(lens);
            Camera.NearClipPlane = Math.Max(.001f, about.Float("Near", .1f));
            Camera.FarClipPlane = Math.Max(Camera.NearClipPlane + 1, about.Float("Far", 500));
        }
        if (director?.Step(delta, Characters.Camera(world!, delta)) is { } pose)
        {
            Look(pose);
            var ahead = System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitZ, pose.Rotation);
            lookYaw = MathF.Atan2(-ahead.X, -ahead.Z);
            TellCameras();
            return;
        }
        if (cameraId is null || SceneView.Find(cameraId) is not { } entity)
        {
            Camera.ViewMatrix = Matrix.LookAtRH(new Vector3(6, 5, 9), Vector3.UnitY, Vector3.UnitY);
            return;
        }
        var values = new ComponentReader(SceneView.Records.All[cameraId].Components["Camera"]);
        Camera.VerticalFieldOfView = Math.Clamp(values.Float("FieldOfView", 60), 1, 179);
        entity.Transform.UpdateWorldMatrix();
        entity.Transform.WorldMatrix.Decompose(out _, out Quaternion rotation, out var position);
        Camera.ViewMatrix = Matrix.Invert(Matrix.RotationQuaternion(rotation) * Matrix.Translation(position));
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
