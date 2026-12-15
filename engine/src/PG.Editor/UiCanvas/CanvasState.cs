using System.Numerics;
using System.Text.Json;
using PG.Pages;
using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>
/// Что прислал редактор для окна холста (команда canvas_state): открытый холст, рамки видимых элементов и что рисовать.
/// Рамки — в точках холста, нижние элементы первыми.
/// </summary>
public sealed class CanvasState
{
    public static readonly CanvasState Empty = new();

    public long Version { get; private init; } = -1;

    /// <summary>Id открытого холста; пусто — холстов в сцене нет.</summary>
    public string Canvas { get; private init; } = "";

    /// <summary>Экран в точках холста.</summary>
    public Vector2 Size { get; private init; } = new(1920, 1080);

    public IReadOnlyList<UiDraw> Draws { get; private init; } = [];

    /// <summary>Видимые элементы по порядку рисования: нижние первыми.</summary>
    public IReadOnlyList<string> Ids { get; private init; } = [];

    public IReadOnlyDictionary<string, Rect> Boxes { get; private init; } = new Dictionary<string, Rect>();

    /// <summary>Рамка родителя каждого элемента: в ней он стоит и к ней прилипает.</summary>
    public IReadOnlyDictionary<string, Rect> Around { get; private init; } = new Dictionary<string, Rect>();

    public IReadOnlyDictionary<string, string> Parents { get; private init; } = new Dictionary<string, string>();

    /// <summary>Пустышки: без картинки и текста — сквозь них видно, их рамка рисуется тонкой линией.</summary>
    public IReadOnlySet<string> Plain { get; private init; } = new HashSet<string>();

    /// <summary>Кого расставляет группа (Layout Group): мышью их не двигают, а переставляют.</summary>
    public IReadOnlySet<string> Placed { get; private init; } = new HashSet<string>();

    /// <summary>Выделенные элементы этого холста.</summary>
    public IReadOnlyList<string> Chosen { get; private init; } = [];

    /// <summary>Кого двигать мышью и стрелками: выделенные без своих детей и без тех, кого расставляет группа.</summary>
    public IReadOnlyList<string> Movable { get; private init; } = [];

    /// <summary>Что можно добавить: (заготовка, название).</summary>
    public IReadOnlyList<(string Key, string Title)> Presets { get; private init; } = [];

    public static CanvasState Read(JsonElement answer)
    {
        float[] size = [.. answer.GetProperty("size").EnumerateArray().Select(n => n.GetSingle())];
        var boxes = answer.GetProperty("boxes");
        return new CanvasState
        {
            Version = answer.GetProperty("version").GetInt64(),
            Canvas = answer.GetProperty("canvas").GetString() ?? "",
            Size = new Vector2(size[0], size[1]),
            Draws = DrawReader.Read(answer.GetProperty("draws")),
            Ids = Names(answer, "ids"),
            Boxes = Rects(boxes),
            Around = Rects(answer.GetProperty("around")),
            Parents = answer.GetProperty("parents").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? ""),
            Plain = Names(answer, "plain").ToHashSet(),
            Placed = Names(answer, "placed").ToHashSet(),
            Chosen = Names(answer, "chosen"),
            Movable = Names(answer, "movable"),
            Presets = [.. answer.GetProperty("presets").EnumerateArray().Select(p => (p[0].GetString() ?? "", p[1].GetString() ?? ""))],
        };
    }

    private static Dictionary<string, Rect> Rects(JsonElement from) => from.EnumerateObject().ToDictionary(b => b.Name, b =>
    {
        float[] n = [.. b.Value.EnumerateArray().Select(v => v.GetSingle())];
        return new Rect(n[0], n[1], n[2], n[3]);
    });

    private static List<string> Names(JsonElement from, string name) => [.. from.GetProperty(name).EnumerateArray().Select(n => n.GetString() ?? "")];
}
