using System.Numerics;

namespace PG.Cameras;

/// <summary>Выбирает главную камеру (с наибольшим Priority) и плавно переходит от одной к другой.</summary>
public sealed class CameraDirector(CameraWorld world)
{
    private readonly Dictionary<string, CameraRig> rigs = [];
    private readonly Dictionary<string, CameraPose> poses = [];
    private readonly Dictionary<string, ManagerState> states = [];
    private List<VirtualCamera> cameras = [];
    private List<CameraManager> managers = [];
    private HashSet<string> known = [];
    private VirtualCamera? heroCamera;
    private readonly Dictionary<string, VirtualCamera> mixers = [];        // камера-смесь каждого управляющего Mixing
    private BlendStyle blendStyle;
    private float blendTime = 1;
    private CameraPose output, frozen;
    private string? active, before;         // before — камера, от которой уходим; пока переход идёт, она тоже живёт
    private float blend = 1;

    public CameraDirector(Func<string, Place?> where) : this(new CameraWorld(where)) { }

    /// <summary>Какая камера сейчас снимает.</summary>
    public VirtualCamera? Main { get; private set; }

    /// <summary>Показывать только эту камеру: её выделили в редакторе, а игра стоит.</summary>
    public string Solo { get; set; } = "";

    /// <summary>Код игры может менять важность камер на ходу.</summary>
    public Func<string, int, int> PriorityOf { get; set; } = (_, own) => own;

    /// <summary>managers — управляющие; их камеры узнаются по VirtualCamera.Manager.</summary>
    public void Use(IEnumerable<VirtualCamera> list, IEnumerable<CameraManager>? managerList = null)
    {
        cameras = list.ToList();
        managers = managerList?.ToList() ?? [];
        foreach (var gone in rigs.Keys.Except(cameras.Select(c => c.Id)).ToList())
        {
            rigs.Remove(gone);
            poses.Remove(gone);
        }
        foreach (var gone in states.Keys.Except(managers.Select(m => m.Id)).ToList()) states.Remove(gone);
        foreach (var gone in mixers.Keys.Except(managers.Select(m => m.Id)).ToList())
        {
            mixers.Remove(gone);
            poses.Remove(gone);
        }
        known = managers.Select(m => m.Id).ToHashSet();
        world.PoseOf = id => poses.TryGetValue(id, out var pose) ? pose.Position : null;
    }

    /// <summary>null, если виртуальных камер нет: тогда работает обычная. hero — своя камера героя: снимает, пока нет виртуальных с Priority от нуля.</summary>
    public CameraPose? Step(float delta, HeroCamera? hero = null)
    {
        foreach (var camera in cameras)
        {
            if (world.Where(camera.Id) is not { } home) continue;
            if (!rigs.TryGetValue(camera.Id, out var rig)) rigs[camera.Id] = rig = new CameraRig(world);
            var pose = rig.Step(camera, home, delta);
            poses[camera.Id] = pose with { FieldOfView = Math.Clamp(pose.FieldOfView + world.Widen(camera.Follow), 1, 179) };
        }
        var main = Pick(delta);
        if (hero is { } h && Solo.Length == 0 && (main is null || PriorityOf(main.Id, main.Priority) < h.Priority))
        {
            if (heroCamera is null || heroCamera.Priority != h.Priority || heroCamera.BlendTime != h.BlendTime)
                heroCamera = new VirtualCamera(HeroCamera.Id) { Priority = h.Priority, BlendTime = h.BlendTime };
            main = heroCamera;
            poses[main.Id] = h.Pose;
        }
        Main = main;
        if (main is null)
        {
            active = null;
            return null;
        }
        if (active != main.Id) Switch(main);
        if (blend < 1) blend = Math.Min(1, blend + delta / blendTime);
        if (blend >= 1) output = poses[main.Id];
        else
        {
            var from = before is not null && poses.TryGetValue(before, out var live) ? live : frozen;
            output = CameraPose.Blend(from, poses[main.Id], Ease(blendStyle, blend));
        }
        var (shift, turn) = CameraImpulse.Feel(output.Position, delta);
        return output with { Position = output.Position + Vector3.Transform(shift, output.Rotation), Rotation = Quaternion.Normalize(output.Rotation * turn) };
    }

    /// <summary>Какие камеры сейчас в кадре и с какой долей: во время перехода — обе.</summary>
    public IEnumerable<(string Id, float Weight)> Shown()
    {
        if (Main is null) yield break;
        float part = blend >= 1 ? 1 : Ease(blendStyle, blend);
        yield return (Main.Id, part);
        if (part < 1 && before is not null) yield return (before, 1 - part);
    }

    private VirtualCamera? Pick(float delta)
    {
        if (Solo.Length > 0 && cameras.FirstOrDefault(c => c.Id == Solo && poses.ContainsKey(c.Id)) is { } alone)
            return alone with { Blend = BlendStyle.Cut };
        VirtualCamera? best = null;
        int top = int.MinValue;
        void Offer(VirtualCamera? c, int priority)
        {
            if (c is null || !poses.ContainsKey(c.Id) || priority <= top) return;
            (best, top) = (c, priority);
        }
        foreach (var c in cameras)
            if (!known.Contains(c.Manager)) Offer(c, PriorityOf(c.Id, c.Priority));
        foreach (var m in managers)
        {
            if (!states.TryGetValue(m.Id, out var state)) states[m.Id] = state = new ManagerState(world);
            var own = cameras.Where(c => c.Manager == m.Id && poses.ContainsKey(c.Id)).ToList();
            if (m.Mode == ManagerMode.Mixing)
            {
                // снимает сам управляющий: его кадр — смесь кадров детей
                if (CameraManager.Mix(own.Select(c => (poses[c.Id], c.Weight))) is not { } mixed) continue;
                poses[m.Id] = mixed;
                Offer(mixers.TryGetValue(m.Id, out var mixer) && mixer.Blend == m.Blend && mixer.BlendTime == m.BlendTime
                    ? mixer : mixers[m.Id] = new VirtualCamera(m.Id) { Blend = m.Blend, BlendTime = m.BlendTime }, PriorityOf(m.Id, m.Priority));
                continue;
            }
            var chosen = state.Choose(m, own, own.Any(c => c.Id == active), delta);
            Offer(own.FirstOrDefault(c => c.Id == chosen), PriorityOf(m.Id, m.Priority));
        }
        return best;
    }

    private void Switch(VirtualCamera main)
    {
        (blendStyle, blendTime) = main.BlendFrom.Length > 0 && main.BlendFrom == active ? (main.BlendFromStyle, main.BlendFromTime) : (main.Blend, main.BlendTime);
        // прервали переход на полпути — уходим с того места, где камера сейчас
        before = blend < 1 ? null : active;
        frozen = output;
        blend = active is null || blendTime <= 0 || blendStyle == BlendStyle.Cut ? 1 : 0;     // самая первая включается сразу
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
