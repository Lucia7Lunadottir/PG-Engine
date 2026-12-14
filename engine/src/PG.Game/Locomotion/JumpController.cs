using PG.Core;

namespace PG;

/// <summary>
/// Прыжок: прыгает, когда кнопку отпускают; подержали дольше UltraJumpDuration — большой прыжок.
/// Перенесено из World without Time, JumpController.cs.
/// </summary>
[AddComponentMenu("hero")]
public struct JumpController : IHeroPart
{
    /// <summary>Скорость вверх, метров в секунду.</summary>
    [Default(5f)]
    [Min(0f)]
    public float JumpPower;

    [Default(10f)]
    [Min(0f)]
    public float UltraJumpPower;

    /// <summary>Насколько большой прыжок сильнее бросает вперёд: 0 — как обычный, 1 — во столько же раз, во сколько он выше.</summary>
    [Default(1f)]
    [Min(0f)]
    public float ForwardJumpMultiplier;

    /// <summary>Сколько держать кнопку до большого прыжка.</summary>
    [Default(0.53f)]
    [Min(0f)]
    [Max(10f)]
    public float UltraJumpDuration;

    public bool IsJumping { get; private set; }

    /// <summary>Держит кнопку, стоя на земле: готовится.</summary>
    public bool IsHoldingGround { get; private set; }

    /// <summary>Додержала: будет большой прыжок.</summary>
    public readonly bool IsUltraReady => IsHoldingGround && held >= UltraJumpDuration;

    private float held, age;

    private const float AirDrag = .25f;
    private const float LeaveTime = .1f;        // за это время прыжок отрывает от земли

    public void Read(ComponentReader c)
    {
        JumpPower = c.Float("JumpPower", 5);
        UltraJumpPower = c.Float("UltraJumpPower", 10);
        ForwardJumpMultiplier = c.Float("ForwardJumpMultiplier", 1);
        UltraJumpDuration = c.Float("UltraJumpDuration", .53f);
    }

    internal void Update(ButtonControl jump, in CharacterBody body, in Transform t, ref Movement movement, ref GravityCharacter gravity, ref CharacterController controller, float delta)
    {
        (held, age) = (held + delta, age + delta);
        if (IsJumping && controller.IsGrounded && age > LeaveTime) Land(ref movement);
        if (controller.IsGrounded && !IsJumping && !gravity.UseDrag) controller.StopInertia();
        if (jump.Pressed && gravity.IsGrounded && !IsJumping) (IsHoldingGround, held) = (true, 0);
        if (!jump.Released || !IsHoldingGround) return;

        float power = IsUltraReady ? UltraJumpPower : JumpPower;
        if (movement.IsMoving && gravity.IsGrounded)
        {
            float factor = 1 + (power / Math.Max(.01f, JumpPower) - 1) * ForwardJumpMultiplier;
            controller.Throw(body.Forward(t) * (movement.CurrentSpeed + movement.SlideSpeed) * factor, AirDrag);
        }
        gravity.YVelocity = power;
        (IsHoldingGround, IsJumping, age, movement.Paused) = (false, true, 0, true);
    }

    private void Land(ref Movement movement) => (IsJumping, IsHoldingGround, movement.Paused) = (false, false, false);
}
