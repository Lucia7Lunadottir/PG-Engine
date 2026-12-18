using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент ParticleSystem в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct ParticleSystem
{
    [Choice("CPU", "GPU")]
    public string Simulation;

    [Default(true)]
    public bool PlayOnAwake;

    [Default(true)]
    public bool Loop;

    [Default(2f)]
    [Min(0.05f)]
    [Max(600f)]
    public float Duration;

    [ShowIf("Simulation", "CPU")]
    public bool Prewarm;

    [Min(0f)]
    [Max(600f)]
    [ShowIf("Simulation", "CPU")]
    public float Delay;

    [Default(1000)]
    [Min(1f)]
    [Max(20000f)]
    [ShowIf("Simulation", "CPU")]
    public int MaxParticles;

    [Header("Emitting")]
    [Choice("Stream", "Burst")]
    public string Emission;

    [Default(50f)]
    [Min(0f)]
    [Max(200000f)]
    [ShowIf("Emission", "Stream")]
    public float Rate;

    [Min(0f)]
    [ShowIf("Emission", "Stream")]
    [ShowIf("Simulation", "CPU")]
    public float RateOverDistance;

    [Default(50)]
    [Min(1f)]
    [Max(200000f)]
    [ShowIf("Emission", "Burst")]
    public int Count;

    [Header("Birth")]
    [Default(2f)]
    [Min(0.01f)]
    [Max(60f)]
    public float Lifetime;

    [Default(0.3f)]
    [Min(0f)]
    [Max(0.95f)]
    public float LifetimeSpread;

    [Default(2f)]
    [Min(-1000f)]
    public float Speed;

    [Default(0.3f)]
    [Min(0f)]
    [Max(1f)]
    public float SpeedSpread;

    [Default(0.2f)]
    [Min(0f)]
    public float StartSize;

    [Default(0.3f)]
    [Min(0f)]
    [Max(0.95f)]
    public float SizeSpread;

    [Default(true)]
    [ShowIf("Simulation", "CPU")]
    public bool RandomRotation;

    [Header("Source")]
    [Choice("Cone", "Sphere", "Hemisphere", "Box", "Circle", "Disk", "Edge", "Mesh")]
    public string Shape;

    [Choice("Self", "Model")]
    [ShowIf("Shape", "Mesh")]
    [Tooltip("Self — модель этого же объекта, и если она двигается (Animator), частицы рождаются на ней в её позе сейчас; Model — модель из файла. Считается на процессоре, даже если выбран GPU")]
    public string MeshFrom;

    [ShowIf("Shape", "Mesh")]
    [ShowIf("MeshFrom", "Model")]
    public ModelLink MeshModel;

    [Default(0.2f)]
    [Min(0f)]
    public float Radius;

    [Default(25f)]
    [Min(0f)]
    [Max(180f)]
    public float Angle;

    [Choice("World", "Local")]
    [ShowIf("Simulation", "CPU")]
    public string Space;

    /// <summary>
    /// Для 2D: частицы рождаются и летят только в плоскости XY источника, ничего не уходит в глубину — поэтому
    /// и Collision попадает в Collider2D и плитки. Считается на процессоре.
    /// </summary>
    [Header("2D")]
    public bool Flat2D;

    /// <summary>2D: кто впереди среди спрайтов и плиток на той же глубине (как SortingOrder у SpriteRenderer).</summary>
    [ShowIf("Flat2D", true)]
    public int SortingOrder;

    [Header("OverLife")]
    [Kind("gradient")]
    [GradientDefault(0f, "#ffcc66", 0f, 0.08f, "#ffc460", 1f, 0.85f, "#ff4a1a", 0.6f, 1f, "#ff330d", 0f)]
    public float[] Colors;

    [Default(1f)]
    [Min(0f)]
    public float Glow;

    [Kind("ramp")]
    [CurveDefault(0f, 1f, 1f, 0.25f)]
    public float[] SizeOverLife;

    [Min(-3600f)]
    public float Spin;

    [Header("Motion")]
    [Min(-100f)]
    public float Gravity;

    [Min(0f)]
    public float Drag;

    [ShowIf("Simulation", "CPU")]
    public Vector3 Wind;

    [Min(-3600f)]
    [ShowIf("Simulation", "CPU")]
    public float Orbit;

    [Min(0f)]
    [ShowIf("Simulation", "CPU")]
    public float SpeedLimit;

    [Min(0f)]
    public float Turbulence;

    [Default(1f)]
    [Min(0.01f)]
    [ShowIf("Simulation", "CPU")]
    public float TurbulenceScale;

    [Header("Collisions")]
    [ShowIf("Simulation", "CPU")]
    public bool Collision;

    [Default(0.4f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Collision", true)]
    [ShowIf("Simulation", "CPU")]
    public float Bounce;

    [Default(0.2f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Collision", true)]
    [ShowIf("Simulation", "CPU")]
    public float Friction;

    [Min(0f)]
    [Max(1f)]
    [ShowIf("Collision", true)]
    [ShowIf("Simulation", "CPU")]
    public float LifeLoss;

    [Header("TrailsAndChildren")]
    [ShowIf("Simulation", "CPU")]
    public bool Trails;

    [Default(0.4f)]
    [Min(0.02f)]
    [Max(10f)]
    [ShowIf("Trails", true)]
    [ShowIf("Simulation", "CPU")]
    public float TrailTime;

    [Default(0.5f)]
    [Min(0f)]
    [ShowIf("Trails", true)]
    [ShowIf("Simulation", "CPU")]
    public float TrailWidth;

    [OnlyWith("ParticleSystem")]
    [ShowIf("Simulation", "CPU")]
    public ObjectLink OnDeath;

    [Default(10)]
    [Min(0f)]
    [Max(1000f)]
    [ShowIf("Simulation", "CPU")]
    public int OnDeathCount;

    [Header("Drawing")]
    [Choice("Billboard", "Stretched", "Horizontal", "Mesh", "None")]
    public string Render;

    [Default(0.1f)]
    [Min(0f)]
    [ShowIf("Render", "Stretched")]
    public float Stretch;

    [ShowIf("Render", "Mesh")]
    public ModelLink Model;

    [Choice("Additive", "Transparent")]
    public string Blend;

    public TextureLink Texture;

    [Default(1)]
    [Min(1f)]
    [Max(64f)]
    [ShowIf("Simulation", "CPU")]
    public int TilesX;

    [Default(1)]
    [Min(1f)]
    [Max(64f)]
    [ShowIf("Simulation", "CPU")]
    public int TilesY;

    [Default(1f)]
    [Min(0f)]
    [Max(100f)]
    [ShowIf("Simulation", "CPU")]
    public float Cycles;

    [Header("Lighting")]
    public bool CastLight;

    [Default(1f)]
    [Min(0f)]
    [ShowIf("CastLight", true)]
    public float LightPower;

    [Default(2f)]
    [Min(0.05f)]
    [Max(100f)]
    [ShowIf("CastLight", true)]
    [Tooltip("докуда достаёт свет каждой частицы, метров")]
    public float LightRange;

    [Default(1f)]
    [Range(0f, 1f)]
    [ShowIf("CastLight", true)]
    [Tooltip("какая доля частиц светит")]
    public float LightRatio;

    [Default(8)]
    [Min(1f)]
    [Max(64f)]
    [ShowIf("CastLight", true)]
    [Tooltip("больше ламп у этого источника не бывает: каждая лампа стоит кадра")]
    public int LightsMax;

    [Choice("Particle", "Own")]
    [ShowIf("CastLight", true)]
    public string LightColorFrom;

    [ShowIf("CastLight", true)]
    [ShowIf("LightColorFrom", "Own")]
    public Color LightColor;

    [Kind("ramp")]
    [CurveDefault(0f, 1f)]
    [ShowIf("CastLight", true)]
    [Tooltip("сила света за жизнь частицы; умножается и на её прозрачность")]
    public float[] LightOverLife;

    [ShowIf("CastLight", true)]
    [Tooltip("дальность растёт и падает вместе с размером частицы")]
    public bool LightSizeRange;
}
