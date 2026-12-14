using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент NavMesh в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("hero")]
public struct NavMesh
{
    [Default(0.4f)]
    [Min(0.05f)]
    [Max(10f)]
    public float AgentRadius;

    [Default(1.6f)]
    [Min(0.2f)]
    [Max(50f)]
    public float AgentHeight;

    [Default(45f)]
    [Min(0f)]
    [Max(85f)]
    public float MaxSlope;

    [Default(0.4f)]
    [Min(0f)]
    [Max(10f)]
    public float StepHeight;

    [Default(0.2f)]
    [Min(0.05f)]
    [Max(2f)]
    public float CellSize;

    [Default(true)]
    public bool ShowInScene;

    [Default(true)]
    [Tooltip("Пересчитывать карту в «Сцене» после каждой правки. Выключено — показывается запечённая")]
    public bool AutoUpdate;

    [Kind("hidden")]
    public string Baked;

    [InspectorButton("bake_nav")]
    public string Bake;
}
