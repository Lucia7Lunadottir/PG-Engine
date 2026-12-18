namespace PG.Components;

/// <summary>
/// Компонент TrailRenderer: след за движущимся объектом — от меча, кометы, крыльев. Точки ставит движок сам, кода не нужно.
/// Хвост тает за Time секунд, ширина и цвет идут от объекта к хвосту.
/// Движок читает этот компонент из сцены по именам полей.
/// </summary>
[AddComponentMenu("render")]
public struct TrailRenderer
{
    /// <summary>Сколько секунд живёт точка следа.</summary>
    [Default(1f)]
    [Min(0.02f)]
    [Max(30f)]
    public float Time;

    /// <summary>Новая точка ставится, когда объект ушёл от прошлой хотя бы на столько метров.</summary>
    [Default(0.1f)]
    [Min(0.001f)]
    public float MinVertexDistance;

    /// <summary>Оставлять ли след. Выключи из кода — след дотает и пропадёт.</summary>
    [Default(true)]
    public bool Emitting;

    [Header("Width")]
    [Default(0.2f)]
    [Min(0f)]
    public float StartWidth;

    [Default(0f)]
    [Min(0f)]
    public float EndWidth;

    [Header("Color")]
    [Default("#ffffff")]
    public Color StartColor;

    [Default("#ffffff")]
    public Color EndColor;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float StartOpacity;

    [Default(0f)]
    [Min(0f)]
    [Max(1f)]
    public float EndOpacity;

    /// <summary>Additive — светится и складывается со всем позади. Alpha — обычная полупрозрачность.</summary>
    [Choice("Additive", "Alpha")]
    [Default("Additive")]
    public string Blend;

    /// <summary>Края ленты мягко тают. Выключено — сплошная полоса.</summary>
    [Default(true)]
    public bool SoftEdges;

    public TextureLink Texture;
}
