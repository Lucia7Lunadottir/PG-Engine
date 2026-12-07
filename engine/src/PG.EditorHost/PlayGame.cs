using System.Diagnostics;
using System.Text.Json;
using PG.Cameras;
using PG.Core;
using PG.Devices;
using Stride.Core.Mathematics;
using Entity = Stride.Engine.Entity;

namespace PG.EditorHost;

/// <summary>Окно «Игра»: работают системы и физика, смотрим из камеры сцены. preview — мир стоит, виден только кадр.</summary>
public sealed class PlayGame(Messages messages, FrameMemory memory, GameCode code, bool preview) : HostGame(messages, memory)
{
    private const float PausedStep = 1f / 60f;
    private const float LongestStep = .1f;      // после зависания мир не прыгает далеко вперёд
    private readonly Stopwatch clock = new();
    private readonly Gamepads gamepads = new();
    private World? world;
    private ScenePhysics? physics;
    private SceneAnimators? animators;
    private bool paused, oneStep;
    private JsonElement actions;
    private string? cameraId;
    private CameraDirector? director;
    private CameraWorld? cameras;

    protected override void SceneLoaded()
    {
        world?.Dispose();
        world = World.Current = new World(code);
        world.Failed += (system, e) => Messages.Send(new { type = "error", text = $"{system}: {e.Message}\n{UserLines(e)}" });
        world.Input.Load(actions);
        world.Load(SceneView.Records);
        foreach (var id in SceneView.Records.All.Keys) ScenePhysics.MeasureCharacter(world, SceneView, id);
        physics = null;
        if (!preview)
        {
            physics = new ScenePhysics(world, SceneView);
            physics.Start();
        }
        animators = new SceneAnimators(world, SceneView, Assets);
        if (!preview) animators.Problem += (key, file) => Messages.Send(new { type = "error", key, text = file });
        animators.Load();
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
        FindCamera();
    }

    protected override void ActionsChanged(JsonElement list)
    {
        actions = list;
        world?.Input.Load(list);
    }

    /// <summary>keys и buttons — всё, что нажато сейчас; dx, dy, wheel — сколько сдвинулось с прошлого сообщения.</summary>
    protected override void InputChanged(JsonElement state)
    {
        if (world is null) return;
        var now = world.Input.Now;
        now.Clear("Key/");
        foreach (var name in new[] { "Left", "Right", "Middle" }) now.Set($"Mouse/{name}", 0f);
        bool used = false;
        if (state.TryGetProperty("pressed", out var pressed) && pressed.ValueKind == JsonValueKind.Array)
            foreach (var name in pressed.EnumerateArray())
                if (name.GetString() is { } control && (control.StartsWith("Key/", StringComparison.Ordinal) || control.StartsWith("Mouse/", StringComparison.Ordinal)))
                {
                    now.Set(control, 1f);
                    used = true;
                }
        var c = new ComponentReader(state);
        var move = new System.Numerics.Vector2(c.Float("dx", 0), -c.Float("dy", 0));
        now.Set("Mouse/Delta", now.Vector("Mouse/Delta") + move);       // до кадра может прийти несколько движений
        now.Set("Mouse/Wheel", now.Value("Mouse/Wheel") + c.Float("wheel", 0));
        if (used || move != default) now.Device = DeviceKind.Keyboard;
    }

    /// <summary>Кадр мышь уже увидел: дальше она стоит, пока не сдвинут снова.</summary>
    private void EndMouseMove()
    {
        world!.Input.Now.Set("Mouse/Delta", System.Numerics.Vector2.Zero);
        world.Input.Now.Set("Mouse/Wheel", 0f);
    }

    protected override void Paused(bool on) => paused = on;

    protected override void Step() => oneStep = true;

    private CameraDirector MakeDirector()
    {
        cameras = new CameraWorld(PlaceOf)
        {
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
        foreach (var (id, _) in SceneView.Records.With("VirtualCamera"))
        {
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
        gamepads.Update(world.Input.Now);
        if (!preview && (!paused || oneStep)) world.Step(delta);
        if (cameras is not null)
        {
            cameras.Look = preview || paused ? default : LookInput(delta);
            cameras.Aspect = (float)GraphicsDevice.Presenter.BackBuffer.Width / GraphicsDevice.Presenter.BackBuffer.Height;
        }
        animators?.Step(delta);
        TellWatched();
        oneStep = false;
        EndMouseMove();
        foreach (var (id, entity) in world.Entities())
            if (SceneView.Find(id) is { } shown)
            {
                Place(shown, entity.GetComponent<Transform>());
                if (!entity.HasComponent<Character>()) continue;
                bool seen = !Characters.HidesBody(entity);
                if (shown.Get<Stride.Engine.ModelComponent>() is { } body) body.Enabled = seen;
                if (shown.Get<PG.Rendering.Animation.BatchedModel>() is { } model) model.Visible = seen;
            }
        LookThroughCamera(camera);
    }

    private static void Place(Entity shown, in Transform t)
    {
        shown.Transform.Position = new Vector3(t.Position.X, t.Position.Y, t.Position.Z);
        shown.Transform.Rotation = new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W);
        shown.Transform.Scale = new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z);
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
        if (SceneView.Find(id) is not { Scene: not null } entity) return null;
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
        gamepads.Dispose();
        base.Destroy();
    }
}
