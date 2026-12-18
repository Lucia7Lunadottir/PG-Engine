using System.Numerics;

namespace PG.Components;

/// <summary>
/// Поле из плиток в плоскости XY объекта: лист Tileset делится на Columns × Rows плиток, а инструмент «Плитки» в
/// «Сцене» кладёт их по клеткам CellSize. Клетка (0, 0) — от точки объекта вправо и вверх. С Collision занятые клетки
/// твёрдые, как Collider2D: по ним ходят и в них упираются.
/// </summary>
[AddComponentMenu("2d")]
public struct Tilemap
{
    public TextureLink Tileset;

    [Default(1)]
    [Min(1)]
    public int Columns;

    [Default(1)]
    [Min(1)]
    public int Rows;

    [Default(1f, 1f)]
    public Vector2 CellSize;

    [Default("#ffffff")]
    public Color Color;

    [Default(true)]
    public bool Collision;

    /// <summary>Больше — ближе к зрителю среди спрайтов и плиток на одной глубине.</summary>
    public int SortingOrder;

    /// <summary>Свет сцены влияет на плитки; без галочки — ровно цвет листа.</summary>
    public bool Lit;

    /// <summary>Карта нормалей того же размера, что лист плиток.</summary>
    [ShowIf("Lit", true)]
    [Tooltip("картинка того же размера, что Tileset: выпуклости плиток для света")]
    public TextureLink NormalMap;

    /// <summary>Клетки: «x,y,плитка;…». Пишет инструмент «Плитки».</summary>
    [HideInInspector]
    public string Tiles;
}
