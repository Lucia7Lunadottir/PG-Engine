using System.Numerics;
using PG.Core;

namespace PG;

/// <summary>
/// Ходьба, бег и поворот. Перенесено из World without Time, Movement.cs.
/// В редакторе называется ThirdPersonMovement (или FirstPersonMovement).
/// </summary>
public struct Movement : IHeroPart
{
    public float MoveSpeed, RunSpeed;

    /// <summary>За сколько секунд тело доворачивает туда, куда жмут.</summary>
    public float TurnSmoothTime;

    /// <summary>Куда идёт шаг: 0 — сразу куда жмут (тело доворачивает следом), 1 — куда смотрит тело: поворачивает дугой.</summary>
    public float MoveFollowsBody;

    /// <summary>false — поворачивается, но не идёт.</summary>
    public bool UseMove;

    /// <summary>Удар держит на месте ещё столько секунд; за столько гаснет бег в начале удара; за столько разгоняется после.</summary>
    public float CombatReleaseDelay, CombatStopTime, CombatResumeTime;

    // --- что происходит сейчас -------------------------------------------------------------------
    public bool IsMoving { get; private set; }
    public bool IsRunning { get; private set; }

    /// <summary>Идёт удар: поворачивается, но не шагает.</summary>
    public bool IsCombatState { get; private set; }

    /// <summary>Выключено на время прыжка: в воздухе летит по инерции.</summary>
    public bool Paused { get; set; }

    public Vector2 Input { get; private set; }
    public Vector3 MoveDirection { get; private set; }

    /// <summary>Для аниматора: 0 — стоит, 0,5 — идёт, 1 — бежит.</summary>
    public float AnimationMove { get; private set; }

    /// <summary>Скорость скольжения по льду.</summary>
    public readonly float SlideSpeed => slide.Length();

    public readonly float CurrentSpeed => IsRunning ? Math.Min(RunSpeed, RunLimit) : MoveSpeed;

    /// <summary>Быстрее не разбежаться: так решила зона RunLimitZone.</summary>
    internal float RunLimit;

    internal bool FirstPerson;
    private bool runToggled;
    private float turnSpeed, combatHold, resume;
    private Vector3 carry, slide;

    private const float AnimationTime = .1f;

    public void Read(ComponentReader c)
    {
        MoveSpeed = c.Float("MoveSpeed", 3);
        RunSpeed = c.Float("RunSpeed", 6);
        TurnSmoothTime = c.Float("TurnSmoothTime", .25f);
        MoveFollowsBody = Math.Clamp(c.Float("MoveFollowsBody", 1), 0, 1);
        UseMove = c.Bool("UseMove", true);
        CombatReleaseDelay = c.Float("CombatReleaseDelay", .05f);
        CombatStopTime = Math.Max(.01f, c.Float("CombatStopTime", .15f));
        CombatResumeTime = Math.Max(.01f, c.Float("CombatResumeTime", .2f));
    }

    /// <summary>Идёт удар. Зовут каждый кадр: обычно это делает MovementEnableBehaviour на состоянии аниматора.</summary>
    public void HoldCombatState() => combatHold = Math.Max(CombatReleaseDelay, .001f);

    internal void Update(InputActions input, float viewYaw, in GroundSurface ground, in CharacterBody body, ref Transform t, ref CharacterController controller, float delta)
    {
        IsCombatState = combatHold > 0;
        combatHold -= delta;
        ReadInput(input);
        resume = IsCombatState ? 0 : Math.Min(1, resume + delta / CombatResumeTime);
        if (Paused) (carry, slide) = (default, default);
        else
        {
            Slide(ground, ref controller, delta);
            Walk(viewYaw, ground, body, ref t, ref controller, delta);
            Carry(ref controller, delta);
        }
        IsMoving = !Paused && !IsCombatState && Input != default;
        AnimationMove += ((IsMoving ? IsRunning ? 1 : .5f : 0) - AnimationMove) * Angles.Part(delta, AnimationTime);
    }

    private void ReadInput(InputActions input)
    {
        var move = input.Vector("Move");
        Input = move.LengthSquared() < .01f ? default : Vector2.Normalize(move);
        var run = input.Button("Sprint");
        // на клавиатуре бег держат, на геймпаде переключают; остановилась — сбросился
        bool keyboard = input.Now.Device == DeviceKind.Keyboard;
        if (!keyboard && run.Pressed) runToggled = !runToggled;
        if (keyboard || Input == default || Paused) runToggled = false;
        if (!Paused) IsRunning = runToggled || keyboard && run.Held;
    }

    private void Walk(float viewYaw, in GroundSurface ground, in CharacterBody body, ref Transform t, ref CharacterController controller, float delta)
    {
        if (FirstPerson) t.Rotation = body.Face(viewYaw);
        if (Input == default) return;
        float target = viewYaw + MathF.Atan2(-Input.X, Input.Y), step = target;
        if (!FirstPerson)
        {
            float angle = Angles.SmoothDamp(body.Facing(t), target, ref turnSpeed, TurnSmoothTime, delta);
            t.Rotation = body.Face(angle);
            step = Angles.Lerp(target, angle, MoveFollowsBody);
        }
        if (!UseMove || IsCombatState) return;
        MoveDirection = Angles.Way(step);
        var velocity = MoveDirection * CurrentSpeed * ground.SpeedMultiplier * resume;
        if (ground.SlideForce > 0) slide = Angles.MoveTowards(slide, velocity, ground.SlideForce * delta);
        else
        {
            carry = velocity;
            controller.Move(velocity * delta);
        }
    }

    /// <summary>Ударила на бегу: остаток скорости гаснет, а не обрывается.</summary>
    private void Carry(ref CharacterController controller, float delta)
    {
        if (!IsCombatState)
        {
            if (Input == default || !UseMove) carry = default;
            return;
        }
        controller.Move(carry * delta);
        carry = Angles.MoveTowards(carry, default, RunSpeed / CombatStopTime * delta);
    }

    /// <summary>Лёд.</summary>
    private void Slide(in GroundSurface ground, ref CharacterController controller, float delta)
    {
        if (ground.SlideForce <= 0) slide = default;
        controller.Move(slide * delta);
        slide = Angles.MoveTowards(slide, default, ground.SlideFriction * delta);
    }
}
