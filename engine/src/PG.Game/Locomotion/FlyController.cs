using PG.Core;

namespace PG;

/// <summary>
/// Полёт пегаса: парение, взлёт и пике. Перенесено из World without Time, FlyController.cs (её 10.12: «скрипт полёта
/// встроить в движок»; обновлено 15.12 по её же словам: «в World without Time она стала куда лучше»).
/// <para>
/// Действия управления: Glide — парить (с клавиатуры — держать, на геймпаде — нажать, ещё раз — перестать), Move — влево
/// и вправо, FlyUp и FlyDown — вверх и пике. Пока летит вперёд, высоту задаёт <b>наклон камеры</b> (Camera Flight):
/// смотришь выше — поднимается, сильно вниз — пикирует; клавиши высоты работают на месте и когда игра просит
/// (<see cref="AltitudeByKeys"/>: захват цели, прицел). Пике даёт скорость, подъём её тратит; кончился разгон —
/// подъём тратит силы (<see cref="MaxStamina"/>; 0 — сил не считать).
/// </para>
/// <para>Пока парит, герой поворачивается за камерой; Tilt — наклон в повороте для анимации (−1 влево … 1 вправо),
/// Vertical — куда ведёт по высоте (−1 … 1). Летать можно запретить: <see cref="Block"/>.</para>
/// </summary>
[AddComponentMenu("hero")]
public partial struct FlyController : IHeroPart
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

    /// <summary>Высота по камере: летим вперёд — высоту задаёт только её наклон; на месте — только клавиши.</summary>
    [Header("Camera Flight")]
    [Default(true)]
    [Tooltip("летим вперёд — высоту задаёт наклон камеры; на месте — клавиши FlyUp и FlyDown")]
    public bool CameraFlight;

    [Default(-12f)]
    [Min(-30f)]
    [Max(10f)]
    [Tooltip("наклон камеры, который считается ровным полётом, градусы (минус — камера чуть сверху)")]
    public float CameraLevelPitch;

    [Default(15f)]
    [Min(0f)]
    [Max(45f)]
    [Tooltip("наклон камеры вверх, который ещё не меняет высоту, градусы")]
    public float CameraDeadZone;

    [Default(55f)]
    [Min(10f)]
    [Max(70f)]
    [Tooltip("наклон камеры вверх, при котором подъём полный, градусы")]
    public float CameraFullAngle;

    [Default(35f)]
    [Min(0f)]
    [Max(58f)]
    [Tooltip("вниз — только когда камера сильно смотрит вниз: с какого наклона ниже ровного начинается снижение, градусы")]
    public float CameraDownDeadZone;

    [Default(55f)]
    [Min(10f)]
    [Max(58f)]
    [Tooltip("наклон ниже ровного, при котором пике полное, градусы")]
    public float CameraDownFullAngle;

    [Default(30f)]
    [Min(1f)]
    [Tooltip("как быстро меняется вертикальная скорость, м/с²")]
    public float CameraVerticalAcceleration;

    [Default(0.3f)]
    [Min(0.01f)]
    [Tooltip("плавность: за сколько секунд полёт и поза догоняют камеру")]
    public float CameraSmoothTime;

    [Default(3.3f)]
    [Min(0f)]
    [Tooltip("снижение, когда камера смотрит ровно, м/с")]
    public float GlideSink;

    [Default(0.4f)]
    [Min(0f)]
    [Tooltip("сколько скорости разгона (м/с) съедает метр подъёма; должно быть больше, чем даёт метр пике, иначе разгон бесконечный")]
    public float SpeedLossPerMeter;

    /// <summary>Запас сил на подъём без разгона. 0 — сил не считать: подниматься можно сколько угодно.</summary>
    [Header("Stamina")]
    [Default(0f)]
    [Min(0f)]
    [Tooltip("запас сил на подъём без разгона; 0 — не считать")]
    public float MaxStamina;

    [Default(10f)]
    [Min(0f)]
    [Tooltip("сколько сил в секунду тратит подъём клавишей")]
    public float StaminaPerSecond;

    [Default(15f)]
    [Min(0f)]
    [Tooltip("сколько сил в секунду возвращается на земле")]
    public float StaminaRecovery;

    /// <summary>Отпустила парение и за это время зажала атаку — парение возвращается (палец ушёл с одной кнопки на другую), секунды.</summary>
    [Header("Gamepad")]
    [Default(0.5f)]
    [Min(0f)]
    [Tooltip("отпустила парение и за это время зажала KeepGlide (атаку) — парение возвращается, секунды")]
    public float KeepGlideGrace;

    public bool IsGliding { get; private set; }
    public bool IsFlyingUp { get; private set; }
    public bool IsDiving { get; private set; }

    /// <summary>Наклон в повороте: −1 влево, 1 вправо.</summary>
    public float Tilt { get; private set; }

    /// <summary>Насколько отклонён Move, пока парит (0…1): параметр Move аниматора в полёте, как AnimationFlyModule в WWT.</summary>
    public float Steering { get; private set; }

    /// <summary>Куда ведёт по высоте: 1 — вверх, −1 — вниз; клавиши или плавный наклон за камерой. Для позы (Fly Vertical).</summary>
    public readonly float Vertical => IsFlyingUp ? 1 : IsDiving ? -1 : cameraVertical;

    /// <summary>Сколько сил осталось (если <see cref="MaxStamina"/> больше нуля).</summary>
    public float Stamina { get; private set; }

    /// <summary>Силы кончились: без разгона не подняться, пока не отдохнёт на земле.</summary>
    public readonly bool IsTired => MaxStamina > 0 && Stamina <= 0;

    /// <summary>Игра просит править высотой только клавишами, даже на лету: захват цели, прицел магии.</summary>
    public bool AltitudeByKeys { get; set; }

    /// <summary>Летать сейчас запрещено (цепи на крыльях, зона без полётов).</summary>
    public readonly bool IsBlocked => blockers > 0;

    /// <summary>
    /// Запретить полёт (true) или снять свой запрет (false). Запреты складываются: полёт вернётся, когда все их снимут.
    /// В воздухе — падает: парение прерывается.
    /// </summary>
    public void Block(bool on) => blockers = Math.Max(0, blockers + (on ? 1 : -1));

    /// <summary>
    /// Что сказать аниматору — те же параметры, что ставил AnimationFlyModule в WWT (её 10.12: «FlyController не работает» —
    /// летала, а аниматор об этом не знал): Fly, Fly Direction (наклон), Jump Fly (взлёт), Dash Down (пике), и Move в полёте —
    /// насколько отклонён стик. У каждого значения несколько имён: какое есть в контроллере, то и сработает.
    /// </summary>
    public readonly (float Value, string[] Names)[] Animation =>
    [
        (IsGliding ? 1 : 0, ["Fly", "Glide", "IsGliding"]), (Tilt, ["Fly Direction", "FlyDirection"]),
        (IsFlyingUp ? 1 : 0, ["Jump Fly", "FlyUp"]), (IsDiving ? 1 : 0, ["Dash Down", "Dive", "FlyDown"]),
        (cameraVertical, ["Fly Vertical", "FlyVertical"]),
        .. IsGliding ? [(Steering, (string[])["Move"])] : Array.Empty<(float, string[])>(),
    ];

    private float speed, held, ground;      // скорость вперёд, сколько держат взлёт, тяжесть на земле
    private bool dragOnGround;
    private int blockers;

    // поля — только здесь: у структуры из нескольких файлов порядок полей должен быть задан в одном (FlyController.Flight.cs, FlyController.Camera.cs — методы)
    private bool keptByOther, upLast, wasUp;    // парение держит атака; из «вверх» и «вниз» последней нажали «вверх»; взлёт шёл в прошлом кадре
    private float clock, released;              // время героя; когда отпустили парение (меньше нуля — давно)
    private float moved;                        // насколько отклонён Move в этом кадре
    private float cameraVertical, cameraVerticalVelocity;       // плавный наклон полёта за камерой (−1 … 1) и как быстро он меняется
    private bool steering;                      // высотой сейчас правит камера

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
        CameraFlight = c.Bool("CameraFlight", true);
        CameraLevelPitch = c.Float("CameraLevelPitch", -12);
        CameraDeadZone = c.Float("CameraDeadZone", 15);
        CameraFullAngle = c.Float("CameraFullAngle", 55);
        CameraDownDeadZone = c.Float("CameraDownDeadZone", 35);
        CameraDownFullAngle = c.Float("CameraDownFullAngle", 55);
        CameraVerticalAcceleration = Math.Max(1, c.Float("CameraVerticalAcceleration", 30));
        CameraSmoothTime = Math.Max(.01f, c.Float("CameraSmoothTime", .3f));
        GlideSink = c.Float("GlideSink", 3.3f);
        SpeedLossPerMeter = c.Float("SpeedLossPerMeter", .4f);
        MaxStamina = Math.Max(0, c.Float("MaxStamina", 0));
        StaminaPerSecond = c.Float("StaminaPerSecond", 10);
        StaminaRecovery = c.Float("StaminaRecovery", 15);
        KeepGlideGrace = c.Float("KeepGlideGrace", .5f);
        Stamina = MaxStamina;
    }
}
