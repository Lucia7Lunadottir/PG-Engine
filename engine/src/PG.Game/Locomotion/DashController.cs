using PG.Core;

namespace PG;

/// <summary>Рывок вперёд. Действие управления — Dash. Перенесено из World without Time, DashController.cs.</summary>
public struct DashController : IHeroPart
{
    public float DashSpeed, DashDuration, DashCooldown;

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
