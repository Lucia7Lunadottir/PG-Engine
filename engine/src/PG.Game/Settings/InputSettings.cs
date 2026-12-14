using System.Numerics;

namespace PG.Settings;

/// <summary>
/// Страница «Input» настроек проекта (ProjectSettings).
/// </summary>
[SettingsPage("project/Input")]
public struct InputSettings
{
    [Default(0.125f)]
    [Range(0f, 0.95f)]
    public float DeadzoneMin;

    [Default(0.925f)]
    [Range(0.05f, 1f)]
    public float DeadzoneMax;

    [Default(0.5f)]
    [Range(0.05f, 1f)]
    public float PressPoint;

    [Default(0.75f)]
    [Range(0.05f, 1f)]
    public float ReleaseThreshold;

    [Default(0.2f)]
    [Min(0.01f)]
    [Max(5f)]
    public float TapTime;

    [Default(0.5f)]
    [Min(0.01f)]
    [Max(5f)]
    public float SlowTapTime;

    [Default(0.4f)]
    [Min(0.01f)]
    [Max(5f)]
    public float HoldTime;

    [Default(0.75f)]
    [Min(0.01f)]
    [Max(5f)]
    public float MultiTapDelay;

    [Choice("PointersAndKeyboardsRespectGameViewFocus", "AllDeviceInputAlwaysGoesToGameView")]
    public string PlayModeInputBehavior;
}
