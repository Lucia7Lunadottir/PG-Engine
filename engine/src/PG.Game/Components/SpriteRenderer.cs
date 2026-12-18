using System.Numerics;

namespace PG.Components;

/// <summary>
/// Спрайт: картинка на плоскости XY объекта, лицом к +Z (к ортокамере 2D-игры). Кусок листа спрайтов — RectPosition и RectSize в пикселях.
/// Размер в мире — пиксели / PixelsPerUnit. Кто впереди при одной глубине — решает SortingOrder.
/// </summary>
[AddComponentMenu("2d")]
public struct SpriteRenderer
{
    public TextureLink Sprite;

    [Default("#ffffff")]
    public Color Color;

    /// <summary>Кусок листа спрайтов: левый верхний угол в пикселях (x вправо, y вниз).</summary>
    public Vector2 RectPosition;

    /// <summary>Ширина и высота куска в пикселях; нули — вся картинка.</summary>
    public Vector2 RectSize;

    /// <summary>Точка опоры в долях куска: (0.5, 0.5) — середина, (0.5, 0) — низ по центру.</summary>
    [Default(0.5f, 0.5f)]
    public Vector2 Pivot;

    [Default(100f)]
    [Min(0.01f)]
    public float PixelsPerUnit;

    public bool FlipX;

    public bool FlipY;

    /// <summary>Больше — ближе к зрителю среди спрайтов на одной глубине.</summary>
    public int SortingOrder;

    /// <summary>Свет сцены влияет на спрайт; без галочки — ровно цвет картинки.</summary>
    public bool Lit;
}
