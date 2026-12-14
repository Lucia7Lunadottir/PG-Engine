using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент CameraManager в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct CameraManager
{
    [Choice("ClearShot", "StateDriven", "Sequencer")]
    public string Mode;

    [Default(10)]
    [Min(-1000f)]
    [Max(1000f)]
    public int Priority;

    [OnlyWith("Animator")]
    [ShowIf("Mode", "StateDriven")]
    public ObjectLink Target;

    [Default(true)]
    [ShowIf("Mode", "Sequencer")]
    public bool Loop;

    [Default(1f)]
    [Min(0f)]
    [Max(60f)]
    [ShowIf("Mode", "ClearShot", "StateDriven")]
    public float MinDuration;
}
