namespace PG.Components;

/// <summary>
/// Связь — линия от объекта к объекту, как у узлов графа (её 19.12: «Edge как у графов, для UI и в 2д тоже»; «2д линии как
/// связь, или точнее просто вид»). В сцене — между объектами (карты на столе, карта мира, дерево умений); внутри Canvas —
/// между элементами интерфейса. Концы сами идут за объектами, когда их двигают. Рисуют PG.Rendering/Views/Lines/EdgeView.cs
/// (сцена) и PG.Ui/UiEdges.cs (холст).
/// </summary>
[AddComponentMenu("2d")]
public struct Edge
{
    /// <summary>Откуда; пусто — от этого объекта.</summary>
    public ObjectLink From;

    /// <summary>Куда.</summary>
    public ObjectLink To;

    /// <summary>Curve — плавная, как в графах; Straight — прямая; Angled — ломаная под прямым углом.</summary>
    [Choice("Curve", "Straight", "Angled")]
    [Default("Curve")]
    public string Shape;

    /// <summary>Куда линия выходит из объекта: Horizontal — вбок, как в графах; Vertical — вверх и вниз, как в дереве.</summary>
    [Choice("Horizontal", "Vertical")]
    [Default("Horizontal")]
    [ShowIf("Shape", "Curve", "Angled")]
    public string Side;

    /// <summary>Как сильно выгибается кривая.</summary>
    [Default(.5f)]
    [Range(0f, 1f)]
    [ShowIf("Shape", "Curve")]
    public float Bend;

    /// <summary>Толщина в точках: на холсте — как есть, в сцене — 100 точек на метр.</summary>
    [Default(4f)]
    [Min(.5f)]
    public float Width;

    [Default("#cad3f5")]
    public Color Color;

    [Default(1f)]
    [Range(0f, 1f)]
    public float Opacity;

    /// <summary>Стрелка на конце, у To.</summary>
    public bool Arrow;

    /// <summary>Сколько не доводить до каждого объекта, в точках: чтобы линия и стрелка не прятались под картой.</summary>
    [Min(0f)]
    public float Gap;

    /// <summary>В сцене — позади спрайтов (иначе поверх).</summary>
    [Default(true)]
    public bool Behind;
}
