using System.Numerics;

namespace PG.Components;

/// <summary>
/// Форма 2D-тела в плоскости XY объекта. Сталкивается со всем остальным в физике (и с 3D тоже): вдоль Z у неё
/// толщина 2 м. Без Rigidbody2D стоит на месте (стены, пол уровня).
/// </summary>
[AddComponentMenu("2d")]
public struct Collider2D
{
    [Choice("Box", "Circle", "Capsule")]
    public string Shape;

    /// <summary>Ширина и высота в метрах (с масштабом объекта); у Circle диаметр — большее из двух.</summary>
    [Default(1f, 1f)]
    public Vector2 Size;

    public Vector2 Offset;

    public bool IsTrigger;

    [Default(0.4f)]
    [Min(0f)]
    public float Friction;

    [Min(0f)]
    [Max(1f)]
    public float Bounciness;
}
