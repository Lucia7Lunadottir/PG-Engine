using PG.Core;

namespace PG;

/// <summary>Полёт пегаса, кадр за кадром: парение (вход и выход), поворот за камерой, клавиши высоты.</summary>
public partial struct FlyController
{
    internal void Update(InputActions input, float cameraYaw, float cameraPitch, in CharacterBody body, ref Transform t, ref Movement movement, ref GravityCharacter gravity, ref CharacterController controller, float delta)
    {
        clock += delta;
        if (gravity.IsGrounded)
        {
            if (IsGliding) Exit(ref movement, ref gravity, ref controller, body, t, keep: false);
            (keptByOther, released) = (false, -1);
            Stamina = Math.Min(MaxStamina, Stamina + StaminaRecovery * delta);
            return;
        }
        Glide(input, ref movement, ref gravity, ref controller, body, t);
        if (!IsGliding)
        {
            FollowCamera(byCamera: false, cameraPitch, ref gravity, delta);
            return;
        }
        var move = input.Vector("Move");
        moved = Math.Min(1, move.Length());
        Steering += (moved - Steering) * Math.Min(1, delta / .2f);
        Steer(move.X, cameraYaw, body, ref t, delta);
        bool byCamera = CameraFlight && !AltitudeByKeys && moved >= .1f;       // летим вперёд — высотой правит только камера
        Keys(input, byCamera, ref gravity, delta);
        FollowCamera(byCamera, cameraPitch, ref gravity, delta);
        if (moved < .1f && !IsDiving && !IsFlyingUp) speed = Step(speed, 0, GlideSpeed * delta);
        else if (speed < GlideSpeed) speed = Step(speed, GlideSpeed, 10 * delta);
        controller.Move(body.Forward(t) * speed * delta);
    }

    private static float Step(float from, float to, float most) => from + Math.Clamp(to - from, -most, most);

    // --- парение ----------------------------------------------------------------------------------------

    /// <summary>
    /// Кнопка парения. С клавиатуры парит, пока её держат; на геймпаде — переключается нажатием (держать её вместе со стиком
    /// камеры неудобно). KeepGlide (атака) держит парение вместо неё, а зажатая вскоре после отпускания — возвращает его.
    /// </summary>
    private void Glide(InputActions input, ref Movement movement, ref GravityCharacter gravity, ref CharacterController controller, in CharacterBody body, in Transform t)
    {
        var glide = input.Button(input.Has("Glide") ? "Glide" : "Jump");      // нет своего действия — та же кнопка, что прыжок, как в WWT
        var keep = input.Button(input.Has("KeepGlide") ? "KeepGlide" : "Attack");
        bool pad = input.Now.Device != DeviceKind.Keyboard;
        if (IsGliding && IsBlocked) Leave(ref movement, ref gravity, ref controller, body, t, remember: false);
        else if (glide.Pressed && IsGliding && pad) Leave(ref movement, ref gravity, ref controller, body, t, remember: false);
        else if (glide.Pressed && !IsGliding && !IsBlocked) Enter(ref movement, ref gravity);
        else if (glide.Released && IsGliding && !pad)
        {
            if (keep.Held) keptByOther = true;
            else Leave(ref movement, ref gravity, ref controller, body, t, remember: true);
        }
        if (keep.Pressed && !IsGliding && !IsBlocked && released >= 0 && clock - released <= KeepGlideGrace)
        {
            Enter(ref movement, ref gravity);           // палец ушёл с одной кнопки на другую: парение возвращается
            (keptByOther, released) = (true, -1);
        }
        if (keep.Released && keptByOther)
        {
            keptByOther = false;
            if (!glide.Held && IsGliding) Leave(ref movement, ref gravity, ref controller, body, t, remember: true);
        }
    }

    /// <summary>Перестала парить в воздухе. remember — запомнить когда: атака может вернуть парение.</summary>
    private void Leave(ref Movement movement, ref GravityCharacter gravity, ref CharacterController controller, in CharacterBody body, in Transform t, bool remember)
    {
        Exit(ref movement, ref gravity, ref controller, body, t, keep: true);
        (keptByOther, released) = (false, remember ? clock : -1);
    }

    private void Enter(ref Movement movement, ref GravityCharacter gravity)
    {
        (ground, dragOnGround) = (gravity.Gravity, gravity.UseDrag);
        (gravity.Gravity, gravity.UseDrag, gravity.YVelocity) = (FlyingGravity, true, Math.Max(gravity.YVelocity, 0));
        (IsGliding, movement.Paused, speed) = (true, true, Math.Max(speed, movement.CurrentSpeed));
    }

    /// <summary>
    /// Перестала парить. В воздухе скорость не пропадает, а гаснет мягко: бросок вперёд — не слабее обычной скорости парения,
    /// если её ведут (отпустила кнопку на лету — летит дальше, а не падает камнем).
    /// </summary>
    private void Exit(ref Movement movement, ref GravityCharacter gravity, ref CharacterController controller, in CharacterBody body, in Transform t, bool keep)
    {
        (gravity.Gravity, gravity.UseDrag) = (ground, dragOnGround);
        if (keep && moved > .04f) speed = Math.Max(speed, GlideSpeed);
        if (keep) controller.Throw(body.Forward(t) * speed, GlideHorizontalDrag);
        (IsGliding, IsFlyingUp, IsDiving, Tilt, Steering, speed, movement.Paused) = (false, false, false, 0, 0, 0, false);
        (steering, wasUp) = (false, false);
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

    // --- клавиши высоты ---------------------------------------------------------------------------------

    /// <summary>
    /// FlyUp и FlyDown. Пока высотой правит камера, клавиши отпущены; остановилась с зажатой — подхватывается.
    /// Вверх и вниз вместе не бывает: главнее та, что нажали последней.
    /// </summary>
    private void Keys(InputActions input, bool byCamera, ref GravityCharacter gravity, float delta)
    {
        var up = input.Button("FlyUp");
        var down = input.Button("FlyDown");
        if (up.Pressed) upLast = true;
        if (down.Pressed) upLast = false;
        bool wantUp = !byCamera && up.Held && (!down.Held || upLast);
        bool wantDown = !byCamera && down.Held && !wantUp;
        FlyUp(wantUp, ref gravity, delta);
        Dive(wantDown, ref gravity, delta);
    }

    /// <summary>Взлёт клавишей: чем дольше держат, тем сильнее. На месте — строго вверх, без толчка вперёд.</summary>
    private void FlyUp(bool wanted, ref GravityCharacter gravity, float delta)
    {
        if (wanted && !wasUp) held = 0;
        wasUp = wanted;
        IsFlyingUp = wanted && (HasMomentum || !IsTired);
        if (!IsFlyingUp) return;
        held += delta;
        float power = MinFlyFactor + (1 - MinFlyFactor) * Math.Clamp(held / FullPowerHoldTime, 0, 1);
        if (HasMomentum) LoseClimbSpeed(Math.Max(0, gravity.YVelocity) * delta);     // есть разгон — подъём тратит его, а не силы
        else Stamina = Math.Max(0, Stamina - StaminaPerSecond * delta);
        gravity.YVelocity = FlyUpForce * power + Math.Min(speed, MaxDiveSpeed);       // как в WWT: набранная скорость уносит вверх
        if (moved >= .1f && speed < Cruise) speed = Step(speed, Cruise, FlyUpForwardAcceleration * delta);
    }

    /// <summary>Пике клавишей: вниз всё быстрее (без сопротивления воздуха); разгон вперёд — за высоту, которую потеряла.</summary>
    private void Dive(bool wanted, ref GravityCharacter gravity, float delta)
    {
        IsDiving = wanted;
        if (!steering) gravity.UseDrag = !IsDiving;
        if (!IsDiving) return;
        gravity.YVelocity = Math.Max(gravity.YVelocity + DiveAcceleration * delta, -MaxDiveSpeed);
        GainDiveSpeed(-gravity.YVelocity * delta);
    }
}
