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

    /// <summary>Спрайт, вырезанный из картинки в «Редакторе спрайтов»: его кусок и опора вместо RectPosition, RectSize, Pivot.</summary>
    [Kind("sprite_slice")]
    [Tooltip("кусок картинки, вырезанный в «Редакторе спрайтов»; пусто — кусок задают поля ниже")]
    public string Slice;

    [Default("#ffffff")]
    public Color Color;

    /// <summary>Кусок листа спрайтов: левый верхний угол в пикселях (x вправо, y вниз).</summary>
    [ShowIf("Slice", "")]
    public Vector2 RectPosition;

    /// <summary>Ширина и высота куска в пикселях; нули — вся картинка.</summary>
    [ShowIf("Slice", "")]
    public Vector2 RectSize;

    /// <summary>Точка опоры в долях куска: (0.5, 0.5) — середина, (0.5, 0) — низ по центру.</summary>
    [Default(0.5f, 0.5f)]
    [ShowIf("Slice", "")]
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

    /// <summary>Карта нормалей того же размера, что картинка: свет ложится на спрайт объёмно (выпуклости, швы, складки).</summary>
    [ShowIf("Lit", true)]
    [Tooltip("картинка того же размера, что Sprite: выпуклости для света. Вырезанный кусок и кадры анимации берутся те же")]
    public TextureLink NormalMap;

    [Default(1f)]
    [Range(0f, 1f)]
    [ShowIf("Lit", true)]
    public float NormalStrength;
}
