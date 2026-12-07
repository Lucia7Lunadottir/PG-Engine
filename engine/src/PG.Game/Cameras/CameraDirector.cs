namespace PG.Cameras;

/// <summary>Выбирает главную камеру (с наибольшим Priority) и плавно переходит от одной к другой.</summary>
public sealed class CameraDirector(CameraWorld world)
{
    private readonly Dictionary<string, CameraRig> rigs = [];
    private readonly Dictionary<string, CameraPose> poses = [];
    private IReadOnlyList<VirtualCamera> cameras = [];
    private CameraPose output, frozen;
    private string? active, before;         // before — камера, от которой уходим; пока переход идёт, она тоже живёт
    private float blend = 1;

    public CameraDirector(Func<string, Place?> where) : this(new CameraWorld(where)) { }

    /// <summary>Какая камера сейчас снимает.</summary>
    public VirtualCamera? Main { get; private set; }

    public void Use(IEnumerable<VirtualCamera> list)
    {
        cameras = list.ToList();
        foreach (var gone in rigs.Keys.Except(cameras.Select(c => c.Id)).ToList())
        {
            rigs.Remove(gone);
            poses.Remove(gone);
        }
    }

    /// <summary>null, если виртуальных камер нет: тогда работает обычная. hero — камера героя, она спорит с ними по Priority.</summary>
    public CameraPose? Step(float delta, HeroCamera? hero = null)
    {
        VirtualCamera? main = null;
        foreach (var camera in cameras)
        {
            if (world.Where(camera.Id) is not { } home) continue;
            if (!rigs.TryGetValue(camera.Id, out var rig)) rigs[camera.Id] = rig = new CameraRig(world);
            poses[camera.Id] = rig.Step(camera, home, delta);
            if (main is null || camera.Priority > main.Priority) main = camera;
        }
        if (hero is { } h && (main is null || h.Priority >= main.Priority))
        {
            main = new VirtualCamera(HeroCamera.Id) { Priority = h.Priority, BlendTime = h.BlendTime };
            poses[main.Id] = h.Pose;
        }
        Main = main;
        if (main is null)
        {
            active = null;
            return null;
        }
        if (active != main.Id) Switch(main);
        if (blend < 1) blend = Math.Min(1, blend + delta / main.BlendTime);
        if (blend >= 1) return output = poses[main.Id];
        var from = before is not null && poses.TryGetValue(before, out var live) ? live : frozen;
        return output = CameraPose.Blend(from, poses[main.Id], Ease(main.Blend, blend));
    }

    private void Switch(VirtualCamera main)
    {
        // прервали переход на полпути — уходим с того места, где камера сейчас
        before = blend < 1 ? null : active;
        frozen = output;
        blend = active is null || main.BlendTime <= 0 || main.Blend == BlendStyle.Cut ? 1 : 0;     // самая первая включается сразу
        active = main.Id;
    }

    private static float Ease(BlendStyle style, float t) => style switch
    {
        BlendStyle.EaseIn => 1 - (1 - t) * (1 - t),
        BlendStyle.EaseOut => t * t,
        BlendStyle.HardIn => 1 - MathF.Pow(1 - t, 4),
        BlendStyle.HardOut => MathF.Pow(t, 4),
        BlendStyle.Linear => t,
        _ => t * t * (3 - 2 * t),
    };
}
