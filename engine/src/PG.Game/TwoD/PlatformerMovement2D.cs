using PG.Core;

namespace PG;

/// <summary>
/// Готовый герой 2D-платформера: бег влево-вправо (действие Move), прыжок (Jump). Двигает Rigidbody2D, лицом
/// поворачивается сам (зеркалит объект по X). Есть SpriteAnimation — сам ставит строки: стоит, бежит, в прыжке.
/// Прыжок прощает: чуть после края платформы (CoyoteTime) и чуть до приземления (JumpBuffer) нажатие ещё считается;
/// отпустила кнопку раньше — прыжок ниже.
/// </summary>
[AddComponentMenu("2d")]
[RequireComponent("Rigidbody2D")]
public struct PlatformerMovement2D : IComponent
{
    [Default(6f)]
    [Min(0f)]
    public float Speed;

    /// <summary>Как быстро набирает и сбрасывает скорость на земле, м/с за секунду.</summary>
    [Default(60f)]
    [Min(0f)]
    public float Acceleration;

    /// <summary>Доля управления в воздухе: 0 — летит как прыгнула, 1 — как на земле.</summary>
    [Default(0.6f)]
    [Min(0f)]
    [Max(1f)]
    public float AirControl;

    /// <summary>Высота прыжка в метрах (если держать кнопку до верха).</summary>
    [Default(2.5f)]
    [Min(0f)]
    public float JumpHeight;

    [Default(0.1f)]
    [Min(0f)]
    public float CoyoteTime;

    [Default(0.1f)]
    [Min(0f)]
    public float JumpBuffer;

    [Default(20f)]
    [Min(0f)]
    public float MaxFallSpeed;

    /// <summary>Строки SpriteAnimation: стоит, бежит, в прыжке; −1 — не трогать.</summary>
    public int IdleRow;

    [Default(1)]
    public int RunRow;

    [Default(2)]
    public int JumpRow;

    /// <summary>Стоит на чём-то.</summary>
    [HideInInspector]
    public bool IsGrounded;

    /// <summary>Куда смотрит: 1 — вправо, −1 — влево.</summary>
    [HideInInspector]
    public float Facing;

    [HideInInspector]
    public float SinceGround;

    [HideInInspector]
    public float SinceJumpPress;

    [HideInInspector]
    public bool Rising;
}

/// <summary>
/// Готовый герой 2D с видом сверху: ходит во все стороны (Move), без силы тяжести. Двигает Rigidbody2D, зеркалит объект
/// по X по ходу. Есть SpriteAnimation — строки «стоит» и «идёт».
/// </summary>
[AddComponentMenu("2d")]
[RequireComponent("Rigidbody2D")]
public struct TopDownMovement2D : IComponent
{
    [Default(5f)]
    [Min(0f)]
    public float Speed;

    [Default(40f)]
    [Min(0f)]
    public float Acceleration;

    public int IdleRow;

    [Default(1)]
    public int WalkRow;

    [HideInInspector]
    public float Facing;
}
