using System.Numerics;
using PG.Core;

namespace PG.Emitters;

public enum EmitterShape { Cone, Sphere, Hemisphere, Box, Circle, Edge, Disk, Mesh }

/// <summary>
/// Поверхность, с которой вылетают частицы (Shape = Mesh): модель объекта, в том числе двигающаяся, или модель из файла.
/// Точка и нормаль — в пространстве источника. Даёт графика (PG.Rendering: MeshEmitSurface).
/// </summary>
public interface IEmitSurface
{
    /// <summary>Случайная точка поверхности (по площади) и куда смотрит поверхность там; null — поверхности пока нет.</summary>
    (Vector3 Place, Vector3 Normal)? Sample(Random random);
}

/// <summary>None — сами частицы не рисуются: видны только их следы.</summary>
public enum ParticleShape { Billboard, Stretched, Horizontal, Mesh, None }

/// <summary>Настройки источника частиц. Значения по умолчанию — те же, что в editor/pg_editor/data/components.json.</summary>
public sealed record ParticleSettings
{
    /// <summary>Сколько считает процессор и сколько — видеокарта.</summary>
    public const int Most = 20_000, MostOnGpu = 200_000;
    private const float LongestLife = 60;

    /// <summary>Считает видеокарта: частиц очень много, но без ударов, следов и ветра.</summary>
    public bool Gpu { get; init; }

    // --- когда и сколько
    public float Rate { get; init; }
    public float RateOverDistance { get; init; }

    /// <summary>Сколько залпом; 0 — потоком.</summary>
    public int Burst { get; init; }
    public bool PlayOnAwake { get; init; }
    public bool Loop { get; init; }
    public bool Prewarm { get; init; }
    public float Duration { get; init; }
    public float Delay { get; init; }

    /// <summary>Больше этого разом не бывает.</summary>
    public int Max { get; init; }

    // --- как рождается
    public float Life { get; init; }
    public float LifeSpread { get; init; }
    public float Speed { get; init; }
    public float SpeedSpread { get; init; }
    public float Size { get; init; }
    public float SizeSpread { get; init; }
    public bool RandomTurn { get; init; }
    public EmitterShape Shape { get; init; }
    public float Radius { get; init; }
    public float Angle { get; init; }

    /// <summary>Shape = Mesh: откуда поверхность — Self (модель этого объекта, с анимацией) или Model (файл MeshModel).</summary>
    public string MeshFrom { get; init; } = "Self";

    public string MeshModel { get; init; } = "";

    /// <summary>Частицы едут вместе с источником.</summary>
    public bool Local { get; init; }

    /// <summary>2D: только в плоскости XY источника; Depth — насколько ближе к камере (порядок среди спрайтов).</summary>
    public bool Flat { get; init; }

    public float Depth { get; init; }

    /// <summary>Шаг глубины одного SortingOrder — тот же, что у спрайтов (SpriteView.OrderStep).</summary>
    public const float OrderStep = .001f;

    // --- как летит
    public float Gravity { get; init; }
    public float Drag { get; init; }
    public Vector3 Wind { get; init; }

    /// <summary>Кружит вокруг источника, радиан в секунду.</summary>
    public float Orbit { get; init; }
    public float Turbulence { get; init; }
    public float TurbulenceScale { get; init; }

    /// <summary>Быстрее не летит; 0 — без ограничения.</summary>
    public float SpeedLimit { get; init; }

    // --- как меняется за жизнь
    public Gradient Colors { get; init; } = null!;
    public Ramp Sizes { get; init; } = Ramp.Flat;
    public float Spin { get; init; }

    // --- столкновения
    public bool Collides { get; init; }
    public float Bounce { get; init; }
    public float Friction { get; init; }

    /// <summary>Какую долю жизни теряет при ударе; 1 — исчезает.</summary>
    public float LifeLoss { get; init; }

    // --- следы
    public bool Trails { get; init; }

    /// <summary>Сколько секунд тянется след.</summary>
    public float TrailTime { get; init; }

    /// <summary>Ширина следа в размерах частицы.</summary>
    public float TrailWidth { get; init; }

    // --- кто рождается, когда эта исчезла
    public string OnDeath { get; init; } = "";
    public int OnDeathCount { get; init; }

    // --- как выглядит
    public ParticleShape Look { get; init; }

    /// <summary>Вытянутая: на сколько секунд полёта.</summary>
    public float Stretch { get; init; }

    /// <summary>Картинка поделена на кадры.</summary>
    public int TilesX { get; init; }
    public int TilesY { get; init; }
    public float Cycles { get; init; }
    public string Texture { get; init; } = "";
    public string Model { get; init; } = "";
    public bool Additive { get; init; }

    /// <summary>Во сколько раз сильнее светить вокруг; 0 — не светят.</summary>
    public float Light { get; init; }

    // --- свет частиц (Emitter.Lights), как модуль Lights в Unity
    /// <summary>Какая доля частиц светит, 0–1.</summary>
    public float LightRatio { get; init; } = 1;

    /// <summary>Больше ламп у одного источника не бывает.</summary>
    public int LightsMax { get; init; } = 8;

    /// <summary>Докуда достаёт свет частицы, метров.</summary>
    public float LightRange { get; init; } = 2;

    /// <summary>Цвет света — цвет частицы; иначе LightColor.</summary>
    public bool LightTint { get; init; } = true;

    /// <summary>Свой цвет света (линейный), если не цвет частицы.</summary>
    public Vector3 LightColor { get; init; } = Vector3.One;

    /// <summary>Сила света по жизни частицы.</summary>
    public Ramp LightCurve { get; init; } = Ramp.Flat;

    /// <summary>Дальность растёт и падает вместе с размером частицы.</summary>
    public bool LightBySize { get; init; }

    /// <summary>
    /// Лампа одной частицы: part — доля прожитого, color — её цвет сейчас, size — её размер сейчас. null — не светит.
    /// Сила — LightPower × кривая по жизни × прозрачность: свет гаснет вместе с частицей. Общее для CPU и GPU.
    /// </summary>
    public (Vector3 Color, float Range)? Lamp(float part, Vector4 color, float size)
    {
        float power = Light * LightCurve.At(part) * Math.Clamp(color.W, 0, 1);
        if (power <= 1e-4f) return null;
        var tint = LightTint ? new Vector3(color.X, color.Y, color.Z) : LightColor;
        float range = LightRange * (LightBySize ? size / Math.Max(Size, 1e-4f) : 1);
        return (tint * power, Math.Max(.05f, range));
    }

    private static Vector3 Linear(Vector3 srgb) => new(MathF.Pow(srgb.X, 2.2f), MathF.Pow(srgb.Y, 2.2f), MathF.Pow(srgb.Z, 2.2f));

    /// <summary>amount — сколько частиц разрешают настройки качества: 1 — все.</summary>
    public static ParticleSettings Read(ComponentReader c, float amount = 1)
    {
        // Mesh — на процессоре: частица рождается на поверхности, которая двигается; у видеокарты формула без памяти
        bool flat = c.Bool("Flat2D", false);
        bool gpu = c.Text("Simulation", "CPU") == "GPU" && c.Text("Shape", "Cone") != "Mesh" && !flat;
        int most = gpu ? MostOnGpu : Most;
        bool burst = c.Text("Emission", "Stream") == "Burst";
        float life = Math.Clamp(c.Float("Lifetime", 2), .01f, LongestLife);
        return new ParticleSettings
        {
            Gpu = gpu,
            Flat = flat,
            Depth = flat ? (int)c.Float("SortingOrder", 0) * OrderStep : 0,
            Rate = burst ? 0 : Math.Clamp(c.Float("Rate", 50) * amount, 0, most),
            RateOverDistance = Math.Clamp(c.Float("RateOverDistance", 0) * amount, 0, 1000),
            Burst = burst ? (int)Math.Clamp(MathF.Ceiling(c.Float("Count", 50) * amount), 0, most) : 0,

            PlayOnAwake = c.Bool("PlayOnAwake", true),
            Loop = c.Bool("Loop", true),
            Prewarm = c.Bool("Prewarm", false),
            Duration = Math.Max(.05f, c.Float("Duration", 2)),
            Delay = Math.Max(0, c.Float("Delay", 0)),
            Max = (int)Math.Clamp(c.Float("MaxParticles", 1000), 1, most),

            Life = life,
            LifeSpread = Math.Clamp(c.Float("LifetimeSpread", .3f), 0, .95f),
            Speed = c.Float("Speed", 2),
            SpeedSpread = Math.Clamp(c.Float("SpeedSpread", .3f), 0, 1),

            Size = Math.Max(0, c.Float("StartSize", .2f)),
            SizeSpread = Math.Clamp(c.Float("SizeSpread", .3f), 0, .95f),
            RandomTurn = c.Bool("RandomRotation", true),

            Shape = c.Enum("Shape", EmitterShape.Cone),
            MeshFrom = c.Text("MeshFrom", "Self"),
            MeshModel = c.Text("MeshModel", ""),
            Radius = Math.Max(0, c.Float("Radius", .2f)),
            Angle = Math.Clamp(c.Float("Angle", 25), 0, 180) * MathF.PI / 180,
            Local = c.Text("Space", "World") == "Local",

            Gravity = c.Float("Gravity", 0),
            Drag = Math.Max(0, c.Float("Drag", 0)),
            Wind = c.Vector("Wind", Vector3.Zero),
            Orbit = c.Float("Orbit", 0) * MathF.PI / 180,
            Turbulence = c.Float("Turbulence", 0),

            TurbulenceScale = Math.Max(.01f, c.Float("TurbulenceScale", 1)),
            SpeedLimit = Math.Max(0, c.Float("SpeedLimit", 0)),

            Colors = Gradient.Read(c.Json("Colors"), Math.Max(0, c.Float("Glow", 1))),
            Sizes = Ramp.Read(c.Json("SizeOverLife")),
            Spin = c.Float("Spin", 0) * MathF.PI / 180,

            Collides = c.Bool("Collision", false),
            Bounce = Math.Clamp(c.Float("Bounce", .4f), 0, 1),
            Friction = Math.Clamp(c.Float("Friction", .2f), 0, 1),
            LifeLoss = Math.Clamp(c.Float("LifeLoss", 0), 0, 1),

            Trails = c.Bool("Trails", false),
            TrailTime = Math.Clamp(c.Float("TrailTime", .4f), .02f, 10),
            TrailWidth = Math.Max(0, c.Float("TrailWidth", .5f)),

            OnDeath = c.Text("OnDeath", ""),
            OnDeathCount = (int)Math.Clamp(c.Float("OnDeathCount", 10), 0, 1000),

            Look = c.Enum("Render", ParticleShape.Billboard),
            Stretch = c.Float("Stretch", .1f),
            TilesX = (int)Math.Clamp(c.Float("TilesX", 1), 1, 64),
            TilesY = (int)Math.Clamp(c.Float("TilesY", 1), 1, 64),
            Cycles = Math.Max(0, c.Float("Cycles", 1)),

            Texture = c.Text("Texture", ""),
            Model = c.Text("Model", ""),
            Additive = c.Text("Blend", "Additive") == "Additive",

            Light = c.Bool("CastLight", false) ? Math.Max(0, c.Float("LightPower", 1)) : 0,

            LightRatio = Math.Clamp(c.Float("LightRatio", 1), 0, 1),
            LightsMax = (int)Math.Clamp(c.Float("LightsMax", 8), 1, 64),

            LightRange = Math.Max(.05f, c.Float("LightRange", 2)),
            LightTint = c.Text("LightColorFrom", "Particle") == "Particle",

            LightColor = Linear(c.Color("LightColor", Vector3.One)),
            LightCurve = Ramp.Read(c.Json("LightOverLife")),
            LightBySize = c.Bool("LightSizeRange", false),
        };
    }
}
