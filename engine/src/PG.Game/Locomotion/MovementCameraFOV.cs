using PG.Core;

namespace PG;

/// <summary>Угол обзора: шире на бегу. Действует на камеры, которые следят за героем. Перенесено из World without Time, MovementCameraFOV.cs.</summary>
[AddComponentMenu("hero")]
public struct MovementCameraFOV : IHeroPart
{
    [Default(60f)]
    [Min(1f)]
    [Max(179f)]
    public float BaseFOV;

    [Default(60f)]
    [Min(1f)]
    [Max(179f)]
    public float WalkFOV;

    [Default(90f)]
    [Min(1f)]
    [Max(179f)]
    public float RunFOV;

    [Default(4f)]
    [Min(0f)]
    [Max(100f)]
    public float FOVSpeed;

    /// <summary>На сколько градусов камера сейчас шире обычного.</summary>
    public float Shift { get; private set; }

    public void Read(ComponentReader c)
    {
        BaseFOV = c.Float("BaseFOV", 60);
        WalkFOV = c.Float("WalkFOV", 60);
        RunFOV = c.Float("RunFOV", 90);
        FOVSpeed = c.Float("FOVSpeed", 4);
    }

    internal void Update(in Movement movement, float delta)
    {
        float target = movement.IsMoving ? movement.IsRunning ? RunFOV : WalkFOV : BaseFOV;
        Shift += (target - BaseFOV - Shift) * (1 - MathF.Exp(-FOVSpeed * delta));
    }
}
