using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Light в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct Light
{
    [Choice("Directional", "Point", "Spot", "Rect")]
    public string Type;

    [Choice("Color", "Temperature")]
    public string Appearance;

    [Default(6570f)]
    [Range(1000f, 20000f)]
    [ShowIf("Appearance", "Temperature")]
    [ColorStrip("kelvin")]
    public float Temperature;

    [Default("#fff2cc")]
    public Color Color;

    [Default(1f)]
    [Min(0f)]
    public float Intensity;

    [Choice("Engine", "Lux", "Lumen", "Candela", "EV100")]
    public string Units;

    [Default(1f)]
    [Min(0f)]
    [Max(16f)]
    [Tooltip("Сколько этого света отражается от стен (отражённый свет); 0 — только прямой")]
    public float IndirectMultiplier;

    [Default(12f)]
    [Min(0.1f)]
    [ShowIf("Type", "Point", "Spot", "Rect")]
    public float Range;

    [Default(1f)]
    [Min(0.01f)]
    [ShowIf("Type", "Rect")]
    [Tooltip("Ширина прямоугольной лампы, метров: окно, экран, панель")]
    public float Width;

    [Default(1f)]
    [Min(0.01f)]
    [ShowIf("Type", "Rect")]
    [Tooltip("Высота прямоугольной лампы, метров")]
    public float Height;

    [Default(45f)]
    [Min(1f)]
    [Max(170f)]
    [ShowIf("Type", "Spot")]
    public float Angle;

    [Default(0.3f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Type", "Spot")]
    public float Softness;

    [Header("Shadows")]
    [Default(true)]
    public bool CastShadows;

    [Default(0f)]
    [Min(0f)]
    [Max(5f)]
    [ShowIf("Type", "Directional")]
    [Tooltip("Контактные тени: мелкие тени у ног и камней, которые карта теней не ловит. Длина пути к солнцу, метров (0.5 — обычно); 0 — выключено. Стоит около 1,5 мс видеокарты")]
    public float ContactShadows;
}
