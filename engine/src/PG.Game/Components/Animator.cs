using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Animator в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct Animator
{
    [Asset("pgcontroller", "controller")]
    public string Controller;

    [Header("Movement Clips", ShowIfEmpty = "Controller")]
    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Idle;

    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Walk;

    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Run;

    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Air;

    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Dash;

    [Header("Action Clips", ShowIfEmpty = "Controller")]
    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Action1;

    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Action2;

    [Kind("clip")]
    [ShowIf("Controller", "")]
    public string Action3;

    [Header("Blending", ShowIfEmpty = "Controller")]
    [Default(0.2f)]
    [Min(0f)]
    [Max(5f)]
    [ShowIf("Controller", "")]
    public float BlendTime;

    [Default(1f)]
    [Min(0f)]
    [Max(10f)]
    [ShowIf("Controller", "")]
    public float WalkRate;

    [Default(1f)]
    [Min(0f)]
    [Max(10f)]
    [ShowIf("Controller", "")]
    public float RunRate;
}
