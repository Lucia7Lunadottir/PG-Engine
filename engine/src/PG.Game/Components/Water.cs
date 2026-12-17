using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Water в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct Water
{
    [Default("#3fc2c9")]
    [Tooltip("цвет на мелководье")]
    public Color Shallow;

    [Default("#0a3552")]
    [Tooltip("цвет в глубине")]
    public Color Deep;

    [Default(3f)]
    [Min(0.05f)]
    [Max(100f)]
    [Tooltip("на сколько метров видно дно")]
    public float Clarity;

    [Default(0.3f)]
    [Min(0f)]
    [Max(3f)]
    [Tooltip("блики на дне от волн — видны на мелководье")]
    public float Caustics;

    [Header("Waves")]
    [Default(0.25f)]
    [Min(0f)]
    [Max(20f)]
    public float WaveHeight;

    [Default(9f)]
    [Min(0.1f)]
    [Max(500f)]
    public float WaveLength;

    [Default(1f)]
    [Min(0f)]
    [Max(20f)]
    public float WaveSpeed;

    [Default(0.35f)]
    [Min(0f)]
    [Max(3f)]
    [Tooltip("мелкая рябь: только свет, вершины не двигаются")]
    public float Ripples;

    [Default(1.5f)]
    [Min(0.05f)]
    [Max(50f)]
    public float RippleSize;

    [Default(0.025f)]
    [Min(0f)]
    [Max(0.3f)]
    public float Refraction;

    [Default(1f)]
    [Min(0f)]
    [Max(3f)]
    [Tooltip("рябь от тех, кто в воде: круги, след, всплески (0 — вода их не замечает)")]
    public float Wakes;

    [Default(300f)]
    [Min(0f)]
    [Max(30000f)]
    [Tooltip("сколько капель в самом сильном всплеске (0 — без брызг); у слабого — меньше, по силе входа. На процессоре всех капель сцены не больше 8192, на видеокарте — 131 072")]
    public float SplashDrops;

    [Tooltip("брызги считает видеокарта: капель можно в десятки раз больше; упавшие капли не оставляют кругов на воде")]
    public bool SplashOnGpu;

    [Header("Flow")]
    [Default(0f)]
    [Min(0f)]
    [Max(20f)]
    [Tooltip("течение, м/с: рябь и пена плывут, быстрая вода в полосах пены. Наклонённая вода течёт сама вниз по склону; круто — водопад")]
    public float FlowSpeed;

    [Default(0f)]
    [Min(-360f)]
    [Max(360f)]
    [Tooltip("куда течёт ровная вода, градусы: 0 — к +X, 90 — к +Z")]
    public float FlowAngle;

    [Header("Shore")]
    [Default("#f4fbff")]
    public Color Foam;

    [Default(0.5f)]
    [Min(0f)]
    [Max(20f)]
    [Tooltip("пена там, где до дна меньше стольких метров")]
    public float FoamWidth;

    [Header("Reflections")]
    [Default(0.95f)]
    [Range(0f, 1f)]
    [Tooltip("насколько вода зеркалит небо и солнце: 1 — зеркало, 0 — матовая")]
    public float Smoothness;

    [Default(1f)]
    [Range(0f, 1f)]
    [Tooltip("отражение предметов: берег, деревья, герой; 0 — только небо. Нужны «Отражения» в Post Processing камеры")]
    public float Reflect;
}
