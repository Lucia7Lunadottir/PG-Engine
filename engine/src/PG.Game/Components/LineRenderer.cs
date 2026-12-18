namespace PG.Components;

/// <summary>
/// Компонент LineRenderer: линия через точки, которые даёт код (<c>Lines.Set(self, points)</c>).
/// Лента всегда повёрнута к камере, ширина и цвет идут от начала к концу. Луч лазера, верёвка, путь, прицел.
/// Движок читает этот компонент из сцены по именам полей.
/// </summary>
[AddComponentMenu("render")]
public struct LineRenderer
{
    /// <summary>Точки — в координатах мира. Выключено — от самого объекта: линия ездит и крутится вместе с ним.</summary>
    [Default(true)]
    public bool UseWorldSpace;

    /// <summary>Замкнуть: от последней точки обратно к первой.</summary>
    public bool Loop;

    [Header("Width")]
    [Default(0.1f)]
    [Min(0f)]
    public float StartWidth;

    [Default(0.1f)]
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

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float EndOpacity;

    /// <summary>Additive — светится и складывается со всем позади (лазер, магия). Alpha — обычная полупрозрачность.</summary>
    [Choice("Additive", "Alpha")]
    [Default("Alpha")]
    public string Blend;

    /// <summary>Края ленты мягко тают. Выключено — сплошная полоса.</summary>
    public bool SoftEdges;

    public TextureLink Texture;
}
