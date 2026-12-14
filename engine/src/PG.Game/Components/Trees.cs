using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Trees в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct Trees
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

    [Header("Planting")]
    [Default(0.8f)]
    [Min(0.01f)]
    [Max(100f)]
    public float MinScale;

    [Default(1.2f)]
    [Min(0.01f)]
    [Max(100f)]
    public float MaxScale;

    [Min(-10f)]
    [Max(10f)]
    public float Sink;

    [Header("Trunk")]
    [Default(true)]
    public bool Collider;

    [Default(0.25f)]
    [Min(0.02f)]
    [Max(50f)]
    [ShowIf("Collider", true)]
    public float TrunkRadius;

    [Default(3f)]
    [Min(0.1f)]
    [Max(200f)]
    [ShowIf("Collider", true)]
    public float TrunkHeight;

    [Kind("hidden")]
    public string Places;
}
