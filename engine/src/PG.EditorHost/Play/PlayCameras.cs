using PG.Cameras;
using PG.Core;
using PG.Rendering;
using Stride.Core.Mathematics;
using Stride.Engine;
using Entity = Friflo.Engine.ECS.Entity;

namespace PG.EditorHost;

/// <summary>Камеры идущей игры: кто сейчас снимает и куда смотрит.</summary>
public sealed class PlayCameras
{
    private readonly World world;
    private readonly SceneView view;
    private readonly CameraComponent lens;
    private readonly CameraWorld eyes;
    private readonly CameraDirector director;

    /// <summary>Какие виртуальные камеры сейчас в кадре и с какой долей.</summary>
    public IEnumerable<(string Id, float Weight)> Shown => director.Shown();
    private string? main;               // объект с компонентом Camera
    private float yaw, pitch;

    /// <summary>lens — чем рисуется кадр.</summary>
    public PlayCameras(World world, SceneView view, CameraComponent lens)
    {
        (this.world, this.view, this.lens) = (world, view, lens);
        eyes = new CameraWorld(PlaceOf)
        {
            Widen = id => world.Find(id) is { } target ? Characters.FieldOfViewShift(target) : 0,
            Children = ChildrenOf,
            Size = SizeOf,
            Sweep = SweepFrom,
            NameOf = id => view.Records.All.TryGetValue(id, out var r) ? r.Name : "",
            StateOf = id => world.Find(id) is { IsNull: false } e && e.HasComponent<Animator>() ? e.GetComponent<Animator>().State : "",
            IsClosed = id => view.Records.All.TryGetValue(id, out var r) && r.Components.TryGetValue("CameraPath", out var rail) && new ComponentReader(rail).Bool("Closed", false),
            MemberRadius = id => view.Records.All.TryGetValue(id, out var r) && r.Components.TryGetValue("TargetGroup", out var g) ? new ComponentReader(g).Float("MemberRadius", 1) : 1,
        };
        director = new CameraDirector(eyes)
        {
            PriorityOf = (id, own) => world.Find(id) is { IsNull: false } e && e.HasComponent<CameraControl>() ? Weight(e.GetComponent<CameraControl>()) : own,
        };
        Find();
    }

    /// <summary>В сцене есть объект с камерой.</summary>
    public bool Any => main is not null;

    /// <summary>Показывать только эту камеру; пусто — как решит игра.</summary>
    public string Solo
    {
        set => director.Solo = value;
    }

    private static VirtualCamera Camera(string id, PG.Core.EntityRecord record)
    {
        var camera = VirtualCamera.Read(id, new ComponentReader(record.Components["VirtualCamera"])) with { Manager = record.Parent ?? "" };
        return record.Components.TryGetValue("OrbitModifier", out var modifier) ? camera.WithModifier(new ComponentReader(modifier)) : camera;
    }

    /// <summary>Сцену поправили: камеры могли смениться.</summary>
    public void Find()
    {
        var records = view.Records;
        eyes.Groups = records.With("TargetGroup").Where(r => records.IsActive(r.Key)).Select(r => r.Key).ToHashSet();
        var managers = records.With("CameraManager").Where(r => records.IsActive(r.Key)).Select(r => CameraManager.Read(r.Key, new ComponentReader(r.Value.Components["CameraManager"]))).ToList();
        director.Use(records.With("VirtualCamera").Where(r => records.IsActive(r.Key))
            .Select(r => Camera(r.Key, r.Value)), managers);
        main = records.All.Keys.FirstOrDefault(id => records.IsActive(id) && records.All[id].Components.ContainsKey("Camera"));
    }

    /// <summary>Кто слушает: герой, если камера следит за ним. В катсцене камера сама по себе — слушает она.</summary>
    public Entity? Listener()
    {
        if (director.Main is not { } now) return null;
        if (now.Id == HeroCamera.Id) return Characters.Hero(world);
        return world.Find(now.Follow) is { IsNull: false } target && target.HasComponent<Movement>() ? target : null;
    }

    /// <summary>Что видит игрок: ширина к высоте. moving — мышь и стик двигают взгляд.</summary>
    public void Listen(float aspect, bool moving, float delta)
    {
        eyes.Look = moving ? LookInput(delta) : default;
        eyes.Aspect = aspect;
        world.ViewAspect = aspect;
    }

    /// <summary>Мышь сообщает, на сколько сдвинулась, а стик — как сильно отклонён.</summary>
    private System.Numerics.Vector2 LookInput(float delta) => world.Input.Vector("Look") * (world.Input.Now.Device == DeviceKind.Keyboard ? 1f : 180f * delta);

    /// <summary>Поставить взгляд кадра.</summary>
    public void Look(float delta)
    {
        world.ViewYaw = null;
        world.ViewPitch = null;
        if (main is not null && view.Records.All.TryGetValue(main, out var brain) && brain.Components.TryGetValue("Camera", out var about))
        {
            var c = new ComponentReader(about);
            lens.NearClipPlane = Math.Max(.001f, c.Float("Near", .1f));
            lens.FarClipPlane = Math.Max(lens.NearClipPlane + 1, c.Float("Far", 500));
            bool flat = c.Bool("Orthographic", false);
            lens.Projection = flat ? Stride.Engine.Processors.CameraProjectionMode.Orthographic : Stride.Engine.Processors.CameraProjectionMode.Perspective;
            lens.OrthographicSize = Math.Max(.01f, c.Float("OrthographicSize", 5)) * 2;      // у Stride — вся высота кадра
            world.ViewOrthographicSize = flat ? lens.OrthographicSize / 2 : null;
        }
        else
        {
            lens.Projection = Stride.Engine.Processors.CameraProjectionMode.Perspective;
            world.ViewOrthographicSize = null;
        }
        if (director.Step(delta, Characters.Camera(world, delta)) is { } pose)
        {
            Show(pose);
            var ahead = System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitZ, pose.Rotation);
            yaw = MathF.Atan2(-ahead.X, -ahead.Z);
            pitch = MathF.Asin(Math.Clamp(ahead.Y, -1, 1));
            Tell();
        }
        else ShowPlain();
    }

    /// <summary>Виртуальных камер нет: смотрит обычная.</summary>
    private void ShowPlain()
    {
        if (main is null || view.Find(main) is not { } entity)
        {
            lens.ViewMatrix = Matrix.LookAtRH(new Vector3(6, 5, 9), Vector3.UnitY, Vector3.UnitY);
            return;
        }
        lens.VerticalFieldOfView = Math.Clamp(new ComponentReader(view.Records.All[main].Components["Camera"]).Float("FieldOfView", 60), 1, 179);
        entity.Transform.UpdateWorldMatrix();
        entity.Transform.WorldMatrix.Decompose(out _, out Quaternion rotation, out var position);
        lens.ViewMatrix = Matrix.Invert(Matrix.RotationQuaternion(rotation) * Matrix.Translation(position));
        world.View = new CameraPose(new(position.X, position.Y, position.Z), new(rotation.X, rotation.Y, rotation.Z, rotation.W), lens.VerticalFieldOfView);
    }

    private void Show(in CameraPose pose)
    {
        lens.VerticalFieldOfView = pose.FieldOfView;
        var rotation = new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W);
        lens.ViewMatrix = Matrix.Invert(Matrix.RotationQuaternion(rotation) * Matrix.Translation(pose.Position.X, pose.Position.Y, pose.Position.Z));
        world.View = pose;
    }

    /// <summary>Камера из Timeline главнее любой своей важности (и камеры героя).</summary>
    private static int Weight(in CameraControl control) => control.Directed > 0 ? int.MaxValue - 1 : control.Priority;

    /// <summary>Сказать коду игры, какая камера снимает, а герою — куда она смотрит.</summary>
    private void Tell()
    {
        var now = director.Main;
        var list = view.Records.With("VirtualCamera");
        for (int i = 0; i < list.Count; i++)
        {
            var id = list[i].Key;
            if (world.Find(id) is not { IsNull: false } entity || !entity.HasComponent<CameraControl>())
                continue;
            ref var control = ref entity.GetComponent<CameraControl>();
            bool live = id == now?.Id;
            (control.JustStarted, control.IsLive) = (live && !control.IsLive, live);
        }
        bool own = now is null || now.Id == HeroCamera.Id;
        world.ViewYaw = own ? null : yaw;
        world.ViewPitch = own ? null : pitch;
    }

    // --- что камеры спрашивают о мире ---------------------------------------------------------------------
    private IReadOnlyList<string> ChildrenOf(string id) =>
        view.Records.All.Where(r => r.Value.Parent == id).OrderBy(r => r.Value.Order).Select(r => r.Key).ToList();

    private System.Numerics.Vector3? SizeOf(string id)
    {
        if (view.Find(id) is not { } entity) return null;
        var box = view.BoxOf(id) is { } b ? b.Extent * 2 : Vector3.One;
        var size = box * entity.Transform.Scale;
        return new(size.X, size.Y, size.Z);
    }

    private float SweepFrom(System.Numerics.Vector3 from, string self, System.Numerics.Vector3 way, float radius) =>
        world.Physics?.Sweep(world.Find(self) ?? default, from, way, radius)?.Fraction ?? 1f;

    private Place? PlaceOf(string id)
    {
        if (view.Find(id) is not { } entity || !view.IsShown(entity)) return null;
        entity.Transform.UpdateWorldMatrix();
        entity.Transform.WorldMatrix.Decompose(out _, out Quaternion q, out var p);
        var turn = new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W);
        // у героя «вперёд» — туда, куда смотрит лицо, а не файл модели
        if (world.Find(id) is { IsNull: false } hero && hero.HasComponent<CharacterBody>() && hero.GetComponent<CharacterBody>().Front is var front and not 0)
            turn *= System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, -front);
        return new Place(new(p.X, p.Y, p.Z), turn);
    }
}
