using PG.Core;

namespace PG;

/// <summary>Рывок вперёд. Действие управления — Dash. Перенесено из World without Time, DashController.cs.</summary>
[AddComponentMenu("hero")]
public struct DashController : IHeroPart
{
    [Default(7.5f)]
    [Min(0f)]
    public float DashSpeed;

    [Default(0.75f)]
    [Min(0f)]
    [Max(5f)]
    public float DashDuration;

    [Default(0.1f)]
    [Min(0f)]
    [Max(60f)]
    public float DashCooldown;

    public bool IsDashing { get; private set; }

    private float left, wait;

    public void Read(ComponentReader c)
    {
        DashSpeed = c.Float("DashSpeed", 7.5f);
        DashDuration = c.Float("DashDuration", .75f);
        DashCooldown = c.Float("DashCooldown", .1f);
    }

    internal void Update(ButtonControl dash, in CharacterBody body, in Transform t, ref CharacterController controller, float delta)
    {
        (left, wait) = (left - delta, wait - delta);
        if (dash.Performed && wait <= 0) (left, wait) = (DashDuration, Math.Max(DashDuration, DashCooldown));
        IsDashing = left > 0;
        if (IsDashing) controller.Move(body.Forward(t) * DashSpeed * delta);
    }
}
