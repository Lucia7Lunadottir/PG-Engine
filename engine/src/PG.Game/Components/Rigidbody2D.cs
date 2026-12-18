namespace PG.Components;

/// <summary>
/// 2D-тело: двигает физика, но только в плоскости XY мира, и вертится только вокруг Z. Форма — Collider2D.
/// Силы, скорость и события столкновений — те же, что у RigidBody (PHYSICS.md).
/// </summary>
[AddComponentMenu("2d")]
[RequireComponent("Collider2D")]
public struct Rigidbody2D
{
    /// <summary>Dynamic — двигает физика, Kinematic — код, Static — стоит.</summary>
    [Choice("Dynamic", "Kinematic", "Static")]
    public string BodyType;

    [Default(1f)]
    [Min(0.001f)]
    public float Mass;

    /// <summary>Доля силы тяжести: 0 — летает, 2 — падает вдвое быстрее.</summary>
    [Default(1f)]
    public float GravityScale;

    /// <summary>Не вертится (персонаж платформера).</summary>
    public bool FreezeRotation;
}
