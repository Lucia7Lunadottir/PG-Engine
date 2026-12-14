using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Scatter в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct Scatter
{
    [Asset("glb", "gltf")]
    public string Model;

    [Asset("pgmat")]
    public string Material;

    [Kind("materials")]
    [HideIf("Model", "")]
    public Dictionary<string, string> Materials;

    [Default(true)]
    public bool Shadows;

    [Default(true)]
    [Tooltip("Самые дальние — снимками модели (impostor): лес до горизонта дёшево. Запекается сам")]
    public bool Impostor;

    [Header("Placement")]
    [Default(50f, 50f)]
    public Vector2 Area;

    [Default(2f)]
    [Min(0f)]
    [Max(10000f)]
    public float Density;

    [Default(1f)]
    [Min(0.05f)]
    [Max(100f)]
    public float Spacing;

    [Default(1)]
    [Min(0f)]
    [Max(1000000f)]
    public int Seed;

    [Header("Rules")]
    [Min(0f)]
    [Max(8f)]
    public int Layer;

    [Default(0.5f)]
    [Range(0f, 1f)]
    [HideIf("Layer", 0)]
    public float LayerAmount;

    [Default(-1000f)]
    [Min(-10000f)]
    [Max(10000f)]
    public float MinHeight;

    [Default(1000f)]
    [Min(-10000f)]
    [Max(10000f)]
    public float MaxHeight;

    [Min(0f)]
    [Max(90f)]
    public float MinSlope;

    [Default(30f)]
    [Min(0f)]
    [Max(90f)]
    public float MaxSlope;

    [Header("Look")]
    [Default(0.8f)]
    [Min(0.01f)]
    [Max(100f)]
    public float MinScale;

    [Default(1.2f)]
    [Min(0.01f)]
    [Max(100f)]
    public float MaxScale;

    [Default(true)]
    public bool Turn;

    [Min(-10f)]
    [Max(10f)]
    public float Sink;

    [Header("Physics")]
    public bool Collider;

    [Default(0.25f)]
    [Min(0.02f)]
    [Max(20f)]
    [ShowIf("Collider", true)]
    public float TrunkRadius;

    [Default(1f)]
    [Min(0.1f)]
    [Max(100f)]
    [ShowIf("Collider", true)]
    public float TrunkHeight;
}
