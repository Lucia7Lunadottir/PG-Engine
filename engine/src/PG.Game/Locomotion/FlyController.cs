using PG.Core;

namespace PG;

/// <summary>
/// Полёт пегаса: парение, взлёт и пике. Перенесено из World without Time, FlyController.cs (её 10.12: «скрипт полёта
/// встроить в движок»). Действия управления: Glide — парить (держать, в воздухе), FlyUp — вверх, FlyDown — пике, Move — влево и
/// вправо. Пока парит, герой поворачивается за камерой; Tilt — наклон в повороте для анимации (−1 влево … 1 вправо).
/// Чего пока нет из WWT: запаса сил (стамины) и зон, где летать нельзя.
/// </summary>
[AddComponentMenu("hero")]
public struct FlyController : IHeroPart
{
    /// <summary>Скорость парения вперёд, м/с.</summary>
    [Header("Glide")]
    [Default(15f)]
    [Min(0f)]
    [Tooltip("скорость парения вперёд, м/с")]
    public float GlideSpeed;

    /// <summary>Градусов в секунду, если Move отклонён до конца; и как быстро догоняет камеру.</summary>
    [Default(90f)]
    [Min(0f)]
    [Tooltip("градусов в секунду при полном Move влево-вправо")]
    public float YawTurnSpeed;

    [Default(5f)]
    [Min(0f)]
    public float CameraFollowSpeed;

    /// <summary>Тяжесть во время парения (медленно опускается) и как гаснет скорость, когда парить перестала.</summary>
    [Default(-4f)]
    [Max(0f)]
    [Tooltip("тяжесть во время парения: медленно опускается")]
    public float FlyingGravity;

    [Default(0.3f)]
    [Min(0f)]
    public float GlideHorizontalDrag;

    /// <summary>Взлёт: сила, доля при коротком нажатии, за сколько секунд набирается полная; скорость вперёд при взлёте.</summary>
    [Header("Fly Up")]
    [Default(20f)]
    [Min(0f)]
    public float FlyUpForce;

    [Default(0.1f)]
    [Min(0f)]
    [Max(1f)]
    [Tooltip("доля силы при коротком нажатии")]
    public float MinFlyFactor;

    [Default(0.5f)]
    [Min(0.01f)]
    [Max(5f)]
    public float FullPowerHoldTime;

    [Default(1.2f)]
    [Min(0f)]
    public float FlyUpForwardMultiplier;

    [Default(15f)]
    [Min(0f)]
    public float FlyUpForwardAcceleration;

    /// <summary>Пике: ускорение вниз (с минусом), предел скорости вниз, разгон вперёд в секунду и его предел сверх GlideSpeed.</summary>
    [Header("Dive")]
    [Default(-20f)]
    [Max(0f)]
    public float DiveAcceleration;

    [Default(35f)]
    [Min(0f)]
    public float MaxDiveSpeed;

    [Default(15f)]
    [Min(0f)]
    public float BoostPerSecond;

    [Default(40f)]
    [Min(0f)]
    public float MaxFallBoost;

    public bool IsGliding { get; private set; }
    public bool IsFlyingUp { get; private set; }
    public bool IsDiving { get; private set; }

    /// <summary>Наклон в повороте: −1 влево, 1 вправо.</summary>
    public float Tilt { get; private set; }

    /// <summary>Насколько отклонён Move, пока парит (0…1): параметр Move аниматора в полёте, как AnimationFlyModule в WWT.</summary>
    public float Steering { get; private set; }

    /// <summary>
    /// Что сказать аниматору — те же параметры, что ставил AnimationFlyModule в WWT (её 10.12: «FlyController не работает» —
    /// летала, а аниматор об этом не знал): Fly, Fly Direction (наклон), Jump Fly (взлёт), Dash Down (пике), и Move в полёте —
    /// насколько отклонён стик. У каждого значения несколько имён: какое есть в контроллере, то и сработает.
    /// </summary>
    public readonly (float Value, string[] Names)[] Animation =>
    [
        (IsGliding ? 1 : 0, ["Fly", "Glide", "IsGliding"]), (Tilt, ["Fly Direction", "FlyDirection"]),
        (IsFlyingUp ? 1 : 0, ["Jump Fly", "FlyUp"]), (IsDiving ? 1 : 0, ["Dash Down", "Dive", "FlyDown"]),
        .. IsGliding ? [(Steering, (string[])["Move"])] : Array.Empty<(float, string[])>(),
    ];

    private float speed, held, ground;      // скорость вперёд, сколько держат взлёт, тяжесть на земле
    private bool dragOnGround;

    public void Read(ComponentReader c)
    {
        GlideSpeed = c.Float("GlideSpeed", 15);
        YawTurnSpeed = c.Float("YawTurnSpeed", 90);
        CameraFollowSpeed = c.Float("CameraFollowSpeed", 5);
        FlyingGravity = c.Float("FlyingGravity", -4);
        GlideHorizontalDrag = c.Float("GlideHorizontalDrag", .3f);
        FlyUpForce = c.Float("FlyUpForce", 20);
        MinFlyFactor = c.Float("MinFlyFactor", .1f);
        FullPowerHoldTime = Math.Max(.01f, c.Float("FullPowerHoldTime", .5f));
        FlyUpForwardMultiplier = c.Float("FlyUpForwardMultiplier", 1.2f);
        FlyUpForwardAcceleration = c.Float("FlyUpForwardAcceleration", 15);
        DiveAcceleration = c.Float("DiveAcceleration", -20);
        MaxDiveSpeed = c.Float("MaxDiveSpeed", 35);
        BoostPerSecond = c.Float("BoostPerSecond", 15);
        MaxFallBoost = c.Float("MaxFallBoost", 40);
    }

    internal void Update(InputActions input, float cameraYaw, in CharacterBody body, ref Transform t, ref Movement movement, ref GravityCharacter gravity, ref CharacterController controller, float delta)
    {
        if (gravity.IsGrounded)
        {
            if (IsGliding) Exit(ref movement, ref gravity, ref controller, body, t, keep: false);
            return;
        }
        var glide = input.Button(input.Has("Glide") ? "Glide" : "Jump");      // нет своего действия — та же кнопка, что прыжок, как в WWT
        if (!IsGliding && glide.Pressed) Enter(ref movement, ref gravity);
        else if (IsGliding && glide.Released)
            Exit(ref movement, ref gravity, ref controller, body, t, keep: true);
        if (!IsGliding) return;
        var move = input.Vector("Move");
        Steering += (Math.Min(1, move.Length()) - Steering) * Math.Min(1, delta / .2f);        Steer(move.X, cameraYaw, body, ref t, delta);
        FlyUp(input.Button("FlyUp"), ref gravity, delta);
        Dive(input.Button("FlyDown"), ref gravity, delta);
        if (move.Length() < .1f && !IsDiving && !IsFlyingUp) speed = Step(speed, 0, GlideSpeed * delta);
        else if (speed < GlideSpeed) speed = Step(speed, GlideSpeed, 10 * delta);
        controller.Move(body.Forward(t) * speed * delta);
    }

    private static float Step(float from, float to, float most) => from + Math.Clamp(to - from, -most, most);

    private void Enter(ref Movement movement, ref GravityCharacter gravity)
    {
        (ground, dragOnGround) = (gravity.Gravity, gravity.UseDrag);
        (gravity.Gravity, gravity.UseDrag, gravity.YVelocity) = (FlyingGravity, true, Math.Max(gravity.YVelocity, 0));
        (IsGliding, movement.Paused, speed) = (true, true, Math.Max(speed, movement.CurrentSpeed));
    }

    /// <summary>Перестала парить. В воздухе скорость не пропадает, а гаснет мягко: бросок вперёд.</summary>
    private void Exit(ref Movement movement, ref GravityCharacter gravity, ref CharacterController controller, in CharacterBody body, in Transform t, bool keep)
    {
        (gravity.Gravity, gravity.UseDrag) = (ground, dragOnGround);
        if (keep) controller.Throw(body.Forward(t) * speed, GlideHorizontalDrag);
        (IsGliding, IsFlyingUp, IsDiving, Tilt, Steering, speed, movement.Paused) = (false, false, false, 0, 0, 0, false);
    }

    /// <summary>Поворот: за камерой и стиком/A-D; наклон — по тому, насколько быстро поворачивает.</summary>
    private void Steer(float side, float cameraYaw, in CharacterBody body, ref Transform t, float delta)
    {
        float yaw = body.Facing(t);
        float follow = MathF.IEEERemainder(cameraYaw - yaw, MathF.Tau) * Math.Min(1, CameraFollowSpeed * delta);
        float turn = Math.Abs(side) > .05f ? -side * YawTurnSpeed * MathF.PI / 180 * delta : 0;
        t.Rotation = body.Face(yaw + follow + turn);
        float wanted = Math.Abs(side) > .05f ? side : Math.Clamp(-(follow + turn) / Math.Max(delta, 1e-4f) / 3, -1, 1);
        Tilt += (wanted - Tilt) * Math.Min(1, 6 * delta);
    }

    private void FlyUp(ButtonControl up, ref GravityCharacter gravity, float delta)
    {
        if (up.Pressed) held = 0;
        IsFlyingUp = up.Held;
        if (!IsFlyingUp) return;
        held += delta;
        float power = MinFlyFactor + (1 - MinFlyFactor) * Math.Clamp(held / FullPowerHoldTime, 0, 1);
        gravity.YVelocity = FlyUpForce * power + Math.Min(speed, MaxDiveSpeed);       // как в WWT: набранная скорость уносит вверх
        float target = GlideSpeed * FlyUpForwardMultiplier;
        if (speed < target) speed = Step(speed, target, FlyUpForwardAcceleration * delta);
    }

    /// <summary>Пике: вниз всё быстрее (без сопротивления воздуха), скорость падения уходит вперёд.</summary>
    private void Dive(ButtonControl down, ref GravityCharacter gravity, float delta)
    {
        IsDiving = down.Held && !IsFlyingUp;
        gravity.UseDrag = !IsDiving;
        if (!IsDiving) return;
        gravity.YVelocity = Math.Max(gravity.YVelocity + DiveAcceleration * delta, -MaxDiveSpeed);
        speed = Math.Min(speed + BoostPerSecond * delta, GlideSpeed + MaxFallBoost);
    }
}
