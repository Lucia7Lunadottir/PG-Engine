using PG.Core;

namespace PG;

/// <summary>Угол обзора: шире на бегу. Действует на камеры, которые следят за героем. Перенесено из World without Time, MovementCameraFOV.cs.</summary>
public struct MovementCameraFOV : IHeroPart
{
    public float BaseFOV, WalkFOV, RunFOV, FOVSpeed;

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
