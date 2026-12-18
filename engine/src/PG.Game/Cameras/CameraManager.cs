using PG.Core;

namespace PG.Cameras;

/// <summary>Как управляющий выбирает одну из своих камер.</summary>
public enum ManagerMode { ClearShot, StateDriven, Sequencer, Mixing }

/// <summary>Управляющий камерами: его дети — виртуальные камеры, снимает одна из них. Компонент CameraManager.</summary>
public sealed record CameraManager(string Id, ManagerMode Mode, int Priority, string Target, bool Loop, float MinDuration)
{
    /// <summary>Как на смешанный кадр переходят с другой камеры (Mixing: снимает сам управляющий).</summary>
    public BlendStyle Blend { get; init; } = BlendStyle.EaseInOut;
    public float BlendTime { get; init; } = 1;

    public static CameraManager Read(string id, ComponentReader c) => new(id,
        Enum.TryParse<ManagerMode>(c.Text("Mode", ""), out var mode) ? mode : ManagerMode.ClearShot,
        (int)c.Float("Priority", 10), c.Text("Target", ""), c.Bool("Loop", true), Math.Max(0, c.Float("MinDuration", 1)))
    {
        Blend = Enum.TryParse<BlendStyle>(c.Text("BlendStyle", ""), out var blend) ? blend : BlendStyle.EaseInOut,
        BlendTime = Math.Max(0, c.Float("BlendTime", 1)),
    };

    /// <summary>Смешать кадры камер по их долям (MixWeight): место и угол обзора — средние, поворот — сферически.</summary>
    public static CameraPose? Mix(IEnumerable<(CameraPose Pose, float Weight)> shots)
    {
        CameraPose mixed = default;
        float total = 0;
        foreach (var (pose, weight) in shots)
        {
            if (weight <= 0) continue;
            total += weight;
            if (total == weight)
            {
                mixed = pose;
                continue;
            }
            mixed = CameraPose.Blend(mixed, pose, weight / total);      // каждая следующая — своей долей от уже набранного
        }
        return total > 0 ? mixed : null;
    }
}

/// <summary>Живой управляющий: помнит, кого выбрал и давно ли.</summary>
internal sealed class ManagerState(CameraWorld world)
{
    private string? chosen;
    private float since, clock;

    /// <summary>children — включённые камеры управляющего по порядку. live — снимает ли он сейчас.</summary>
    public string? Choose(CameraManager manager, IReadOnlyList<VirtualCamera> children, bool live, float delta)
    {
        if (children.Count == 0) return chosen = null;
        since += delta;
        clock = live ? clock + delta : 0;
        var wanted = manager.Mode switch
        {
            ManagerMode.Sequencer => InTurn(manager, children),
            ManagerMode.StateDriven => ByState(manager, children),
            _ => BestView(children),
        };
        bool known = chosen is not null && children.Any(c => c.Id == chosen);
        // последовательность идёт по часам, остальные не мельтешат
        if (known && wanted != chosen && manager.Mode != ManagerMode.Sequencer && since < manager.MinDuration)
            return chosen;
        if (wanted != chosen) since = 0;
        return chosen = wanted;
    }

    /// <summary>Первая по важности, которой ничто не загораживает цель.</summary>
    private string BestView(IReadOnlyList<VirtualCamera> children)
    {
        var order = children.OrderByDescending(c => c.Priority).ToList();
        return (order.FirstOrDefault(Sees) ?? order[0]).Id;
    }

    private bool Sees(VirtualCamera c)
    {
        var seen = c.LookAt.Length > 0 ? c.LookAt : c.Follow;
        if (world.Target(seen) is not { } target || world.PoseOf(c.Id) is not { } eye) return true;
        var from = target.Position + c.LookOffset;
        return world.Sweep(from, seen, eye - from, .1f) > .98f;
    }

    /// <summary>Камера, чьё имя совпало с состоянием аниматора; нет такой — первая.</summary>
    private string ByState(CameraManager manager, IReadOnlyList<VirtualCamera> children)
    {
        var state = world.StateOf(manager.Target);
        return (children.FirstOrDefault(c => world.NameOf(c.Id) == state) ?? children[0]).Id;
    }

    private string InTurn(CameraManager manager, IReadOnlyList<VirtualCamera> children)
    {
        float total = children.Sum(c => c.Hold), at = clock;
        if (total <= 0) return children[0].Id;
        if (manager.Loop) at %= total;
        foreach (var c in children)
        {
            if (at < c.Hold) return c.Id;
            at -= c.Hold;
        }
        return children[^1].Id;
    }
}
