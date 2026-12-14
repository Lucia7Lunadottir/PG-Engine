namespace PG;

/// <summary>
/// Полёт пегаса: высота по наклону камеры и «скорость за высоту» — пике даёт разгон, подъём его тратит, а без разгона
/// тратит силы. Как в World without Time (15.12.2026).
/// </summary>
public partial struct FlyController
{
    /// <summary>Обычная скорость на лету: до неё дотягивает взлёт. Быстрее — это уже разгон.</summary>
    private readonly float Cruise => GlideSpeed * FlyUpForwardMultiplier;

    /// <summary>Разогналась в пике — подъём бесплатный, пока разгон не кончится.</summary>
    public readonly bool HasMomentum => speed > Cruise + .5f;

    /// <summary>
    /// Высота по камере. Ведём всё время, пока летим вперёд: от планирования к подъёму и пике без скачка на границе
    /// мёртвой зоны. Камера смотрит ровно — снижается со скоростью GlideSink.
    /// </summary>
    private void FollowCamera(bool byCamera, float cameraPitch, ref GravityCharacter gravity, float delta)
    {
        float wanted = byCamera ? CameraVertical(cameraPitch) : 0;
        if (wanted > 0 && !HasMomentum && IsTired) wanted = 0;      // нет ни разгона, ни сил — просто планирует
        cameraVertical = SmoothDamp(cameraVertical, wanted, ref cameraVerticalVelocity, CameraSmoothTime, delta);
        if (Math.Abs(cameraVertical) < .001f) cameraVertical = 0;
        if (!byCamera)
        {
            if (steering && IsGliding && !IsDiving) gravity.UseDrag = true;
            steering = false;
            return;
        }
        steering = true;
        gravity.UseDrag = false;
        float extreme = cameraVertical > 0 ? Math.Min(speed, MaxDiveSpeed) : -MaxDiveSpeed;
        float target = -GlideSink + (extreme + GlideSink) * Math.Abs(cameraVertical);
        float y = Step(gravity.YVelocity, target, CameraVerticalAcceleration * delta);
        gravity.YVelocity = y;
        if (y < -GlideSink) GainDiveSpeed((-y - GlideSink) * delta);        // разгон — только за снижение быстрее обычного планирования
        else if (y > 0) PayForClimb(y * delta);
    }

    /// <summary>Наклон камеры (радианы, вверх — больше нуля) → куда вести: 1 — полный подъём, −1 — полное пике, 0 — ровно.</summary>
    public readonly float CameraVertical(float cameraPitch)
    {
        float pitch = cameraPitch * 180 / MathF.PI - CameraLevelPitch;
        if (pitch < 0) return -Part(CameraDownDeadZone, Math.Max(CameraDownFullAngle, CameraDownDeadZone + 1), -pitch);
        return Part(CameraDeadZone, Math.Max(CameraFullAngle, CameraDeadZone + 1), pitch);
    }

    /// <summary>Где value между from и to: 0 — на from и раньше, 1 — на to и дальше.</summary>
    private static float Part(float from, float to, float value) => Math.Clamp((value - from) / (to - from), 0, 1);

    // --- скорость за высоту -----------------------------------------------------------------------------

    /// <summary>Пике даёт скорость за каждый метр вниз — до предела GlideSpeed + MaxFallBoost.</summary>
    private void GainDiveSpeed(float meters)
    {
        if (meters <= 0) return;
        speed = Math.Min(speed + meters * BoostPerSecond / Math.Max(1, MaxDiveSpeed), GlideSpeed + MaxFallBoost);
    }

    /// <summary>Подъём забирает разгон — больше, чем дало бы пике с той же высоты: бесконечно разгоняться нельзя.</summary>
    private void LoseClimbSpeed(float meters) => speed = Math.Max(Math.Min(speed, Cruise), speed - meters * SpeedLossPerMeter);

    /// <summary>Подъём по камере: есть разгон — тратит его, нет — тратит силы (метр стоит столько же, сколько у клавиши).</summary>
    private void PayForClimb(float meters)
    {
        if (HasMomentum) LoseClimbSpeed(meters);
        else Stamina = Math.Max(0, Stamina - meters * StaminaPerSecond / Math.Max(1, FlyUpForce + GlideSpeed));
    }

    /// <summary>Плавно догнать target за smoothTime секунд, без рывка в начале и перелёта в конце.</summary>
    private static float SmoothDamp(float current, float target, ref float velocity, float smoothTime, float delta)
    {
        float omega = 2 / Math.Max(.0001f, smoothTime);
        float x = omega * delta;
        float fade = 1 / (1 + x + .48f * x * x + .235f * x * x * x);
        float change = current - target;
        float step = (velocity + omega * change) * delta;
        velocity = (velocity - omega * step) * fade;
        float result = target + (change + step) * fade;
        if (target - current > 0 != result > target) return result;
        velocity = 0;                                   // перелетел бы цель — встаём на неё
        return target;
    }
}
