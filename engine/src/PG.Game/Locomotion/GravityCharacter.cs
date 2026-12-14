using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>Тяжесть. Перенесено из World without Time, GravityCharacter.cs.</summary>
public struct GravityCharacter : IHeroPart
{
    /// <summary>Метров в секунду за секунду, вниз — с минусом.</summary>
    public float Gravity;

    public bool UseGravity;

    /// <summary>Столько секунд после края ещё считается, что стоит на земле.</summary>
    public float CoyoteTime;

    /// <summary>Быстрее не упадёт. С минусом.</summary>
    public float TerminalFallSpeed;

    /// <summary>Сопротивление воздуха: для парения.</summary>
    public bool UseDrag;
    public float Mass, DragCoeff;

    /// <summary>Как быстро гаснет толчок ветра и его предел. Предел 0 — без предела.</summary>
    public float HorizontalFriction, MaxHorizontalBoost;

    /// <summary>Скорость вверх. Прыжок просто записывает её.</summary>
    public float YVelocity { get; set; }

    /// <summary>На земле — с учётом CoyoteTime.</summary>
    public bool IsGrounded { get; private set; }

    private float coyote;
    private Vector3 boost;

    private const float Stick = -2;         // прижимает к земле

    public void Read(ComponentReader c)
    {
        Gravity = c.Float("Gravity", -9.81f);
        UseGravity = c.Bool("UseGravity", true);
        CoyoteTime = Math.Max(0, c.Float("CoyoteTime", .2f));
        TerminalFallSpeed = c.Float("TerminalFallSpeed", -55);
        UseDrag = c.Bool("UseDrag", false);
        Mass = Math.Max(.01f, c.Float("Mass", 90));
        DragCoeff = c.Float("DragCoeff", 12);
        HorizontalFriction = c.Float("HorizontalFriction", 5);
        MaxHorizontalBoost = c.Float("MaxHorizontalBoost", 25);
    }

    /// <summary>Толкнуть вбок: ветер, взрыв.</summary>
    public void AddHorizontalImpulse(Vector3 impulse)
    {
        boost += impulse with { Y = 0 };
        if (MaxHorizontalBoost > 0 && boost.Length() > MaxHorizontalBoost)
            boost = Vector3.Normalize(boost) * MaxHorizontalBoost;
    }

    internal void Update(ref CharacterController controller, float delta)
    {
        coyote = controller.IsGrounded ? CoyoteTime : coyote - delta;
        IsGrounded = controller.IsGrounded || coyote > 0;
        if (!IsGrounded && UseGravity)
        {
            float drag = UseDrag ? -DragCoeff / Mass * YVelocity * MathF.Abs(YVelocity) : 0;
            YVelocity = Math.Max(YVelocity + (Gravity + drag) * delta, TerminalFallSpeed);
        }
        if (IsGrounded && YVelocity < 0) (YVelocity, boost) = (Stick, default);
        boost = Angles.MoveTowards(boost, default, HorizontalFriction * delta);
        controller.Move((boost + Vector3.UnitY * YVelocity) * delta);
    }

    /// <summary>Упёрлась головой: дальше вверх не тянет.</summary>
    internal void Bump(float real)
    {
        if (YVelocity > 0) YVelocity = Math.Clamp(real, 0, YVelocity);
    }
}
