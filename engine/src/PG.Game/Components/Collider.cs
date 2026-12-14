using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Collider в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("physics")]
public struct Collider
{
    [Choice("Box", "Sphere", "Capsule", "Cylinder", "Mesh")]
    public string Shape;

    [Choice("Model", "Custom")]
    [Tooltip("Model — по габаритам модели, Size — доли. Custom — как в Unity: Center и Size в метрах")]
    public string Fit;

    [ShowIf("Fit", "Custom")]
    public Vector3 Center;

    [Default(1f, 1f, 1f)]
    public Vector3 Size;

    public bool IsTrigger;

    [Header("Surface")]
    [Default(0.6f)]
    [Min(0f)]
    [Max(5f)]
    public float Friction;

    [Min(0f)]
    [Max(1f)]
    public float Bounce;
}
