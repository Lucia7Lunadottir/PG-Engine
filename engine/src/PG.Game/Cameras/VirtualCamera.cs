using System.Numerics;
using PG.Core;

namespace PG.Cameras;

/// <summary>Настройки виртуальной камеры: за кем ехать, на кого смотреть, насколько плавно.</summary>
public sealed record VirtualCamera(string Id)
{
    public int Priority { get; init; }
    public string Follow { get; init; } = "";
    public string LookAt { get; init; } = "";
    public Vector3 Offset { get; init; } = new(0, 3, 6);
    public bool TurnWithTarget { get; init; }
    public float LookHeight { get; init; }
    public float Damping { get; init; }
    public float FieldOfView { get; init; } = 60;
    public float BlendTime { get; init; } = 1;
    public float Shake { get; init; }

    public static VirtualCamera Read(string id, ComponentReader c) => new(id)
    {
        Priority = (int)c.Float("Priority", 10),
        Follow = c.Text("Follow", ""),
        LookAt = c.Text("LookAt", ""),
        Offset = c.Vector("Offset", new(0, 3, 6)),
        TurnWithTarget = c.Bool("TurnWithTarget", false),
        LookHeight = c.Float("LookHeight", .5f),
        Damping = Math.Max(0, c.Float("Damping", .3f)),
        FieldOfView = Math.Clamp(c.Float("FieldOfView", 60), 1, 179),
        BlendTime = Math.Max(0, c.Float("BlendTime", 1)),
        Shake = Math.Max(0, c.Float("Shake", 0)),
    };
}

/// <summary>Камера, которой управляет игрок.</summary>
public readonly record struct HeroCamera(CameraPose Pose, int Priority, float BlendTime)
{
    public const string Id = "\0hero";
}

/// <summary>Где камера, куда смотрит и какой у неё угол обзора.</summary>
public readonly record struct CameraPose(Vector3 Position, Quaternion Rotation, float FieldOfView)
{
    public static CameraPose Blend(in CameraPose a, in CameraPose b, float t) => new(
        Vector3.Lerp(a.Position, b.Position, t),
        Quaternion.Slerp(a.Rotation, b.Rotation, t),
        a.FieldOfView + (b.FieldOfView - a.FieldOfView) * t);
}
