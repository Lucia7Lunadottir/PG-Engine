using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Элементы интерфейса на холсте: якоря и рамки (перенос с editor core/rects.py). Ось Y у RectTransform вверх, а рамка
/// (x, y, ширина, высота) — от левого верхнего угла.
/// </summary>
public static class Rects
{
    public const string Rect = "RectTransform", Canvas = "Canvas";

    /// <summary>Якорь по имени: (от, до) в долях родителя.</summary>
    public static readonly IReadOnlyDictionary<string, (double, double)> Across = new Dictionary<string, (double, double)>
        { ["Left"] = (0, 0), ["Center"] = (.5, .5), ["Right"] = (1, 1), ["Stretch"] = (0, 1) };

    public static readonly IReadOnlyDictionary<string, (double, double)> Down = new Dictionary<string, (double, double)>
        { ["Top"] = (1, 1), ["Center"] = (.5, .5), ["Bottom"] = (0, 0), ["Stretch"] = (0, 1) };

    public static readonly string[] Groups = ["HorizontalLayoutGroup", "VerticalLayoutGroup", "GridLayoutGroup"];

    private static double N(JsonNode? node) => Section.Number(node) ?? throw new FormatException("not a number");

    private static (double, double) Pair(JsonNode? node) => (N(node![0]), N(node[1]));

    /// <summary>Где якоря: левый, правый, верхний и нижний край, в точках.</summary>
    public static (double Left, double Right, double Top, double Bottom) Edges(JsonObject rect, (double X, double Y, double W, double H) parent)
    {
        var ((ax, ay), (bx, by)) = (Pair(rect["AnchorMin"]), Pair(rect["AnchorMax"]));
        return (parent.X + ax * parent.W, parent.X + bx * parent.W, parent.Y + (1 - by) * parent.H, parent.Y + (1 - ay) * parent.H);
    }

    public static (double X, double Y, double W, double H) Box(JsonObject rect, (double X, double Y, double W, double H) parent)
    {
        var (left, right, top, bottom) = Edges(rect, parent);
        var ((px, py), (mx, my)) = (Pair(rect["Pivot"]), Pair(rect["Position"]));
        double w = Math.Max(0, right - left + N(rect["Size"]![0])), h = Math.Max(0, bottom - top + N(rect["Size"]![1]));
        return (left + (right - left) * px + mx - px * w, bottom + (top - bottom) * py - my - (1 - py) * h, w, h);
    }

    /// <summary>Обратно: поставить элемент в рамку where. RectTransform с новыми Position и Size (до 3 знаков).</summary>
    public static JsonObject Placed(JsonObject rect, (double X, double Y, double W, double H) where, (double X, double Y, double W, double H) parent)
    {
        var (left, right, top, bottom) = Edges(rect, parent);
        var (px, py) = Pair(rect["Pivot"]);
        var result = (JsonObject)rect.DeepClone();
        result["Position"] = new JsonArray(R(where.X + px * where.W - left - (right - left) * px), R(bottom + (top - bottom) * py - where.Y - (1 - py) * where.H));
        result["Size"] = new JsonArray(R(where.W - right + left), R(where.H - bottom + top));
        return result;
    }

    private static double R(double v) => Math.Round(v, 3, MidpointRounding.ToEven);

    public static bool IsElement(JsonObject item) => item["components"] is JsonObject c && c.ContainsKey(Rect);

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>Холст, на котором лежит объект; null — не на холсте.</summary>
    public static string? CanvasOf(JsonObject scene, string? id)
    {
        while (id is not null && scene[id] is JsonObject item)
        {
            if (item["components"] is JsonObject c && c.ContainsKey(Canvas)) return id;
            id = Text(item["parent"]);
        }
        return null;
    }

    /// <summary>Рамка элемента на холсте, если его не расставляет группа.</summary>
    public static (double X, double Y, double W, double H) BoxOf(JsonObject scene, string id)
    {
        var item = (JsonObject)scene[id]!;
        var components = (JsonObject)item["components"]!;
        if (components[Canvas] is JsonObject canvas) return (0, 0, N(canvas["Reference"]![0]), N(canvas["Reference"]![1]));
        var parent = Text(item["parent"]);
        var around = parent is not null && scene.ContainsKey(parent) && CanvasOf(scene, parent) is not null ? BoxOf(scene, parent) : (0, 0, 1920, 1080);
        return components[Rect] is JsonObject rect ? Box(rect, around) : around;
    }

    /// <summary>Копия записи в другом родителе: на экране элемент остаётся там же (в группу — место выберет группа).</summary>
    public static JsonObject WithParent(JsonObject scene, string id, string? parent)
    {
        var item = (JsonObject)scene[id]!.DeepClone();
        item["parent"] = parent;
        if (!IsElement(item) || CanvasOf(scene, parent) is null || CanvasOf(scene, id) is null) return item;
        if (Groups.Any(g => ((JsonObject)scene[parent!]!["components"]!).ContainsKey(g))) return item;
        item["components"]![Rect] = Placed((JsonObject)item["components"]![Rect]!, BoxOf(scene, id), BoxOf(scene, parent!));
        return item;
    }
}
