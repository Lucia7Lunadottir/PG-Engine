using System.Numerics;
using PG.Editor.Graphs;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Рисует поле «Аниматора» на общем листе полей узлов (<see cref="NodeSheet"/>): стрелки, плашки, стрелка, которую ведут.
/// </summary>
public sealed class StatePainter
{
    private readonly VisualElement arrows = NodeSheet.Layer();
    private readonly VisualElement boxes = NodeSheet.Layer();
    private readonly VisualElement over = NodeSheet.Layer();
    private readonly Dictionary<string, VisualElement> boxViews = [];

    /// <summary>Слои снизу вверх: стрелки, плашки, стрелка, которую сейчас ведут.</summary>
    public StatePainter(GraphLayout layout, VisualElement field) => Sheet = new NodeSheet(layout, field, arrows, boxes, over);

    /// <summary>Лист поля: сдвиг, масштаб, рамка выделения (общий с графами).</summary>
    public NodeSheet Sheet { get; }

    /// <summary>Нарисовать всё поле заново.</summary>
    public void Paint(StateScene scene)
    {
        boxes.Clear();
        boxViews.Clear();
        foreach (var box in scene.State.Boxes)
        {
            scene.Live.Bars.TryGetValue(box.Id, out float bar);
            bool playing = scene.Live.Bars.ContainsKey(box.Id);
            var view = StateShapes.Box(box, scene.Place(box), scene.Boxes.Contains(box.Id), playing ? bar : null);
            boxViews[box.Id] = view;
            boxes.Add(view);
        }
        PaintArrows(scene);
    }

    /// <summary>Перерисовать только стрелки: плашку тащат, или в игре начался переход.</summary>
    public void PaintArrows(StateScene scene)
    {
        arrows.Clear();
        foreach (var arrow in scene.State.Arrows)
        {
            if (scene.Ends(arrow) is not { } ends) continue;
            var pair = (arrow.From, arrow.To);
            string look = scene.Arrows.Contains(pair) ? "sm-arrow-selected" : scene.Live.Arrows.Contains(pair) ? "sm-arrow-live" : "";
            arrows.Add(StateShapes.Arrow(ends.A, ends.B, arrow.Ids.Count, look));
        }
    }

    /// <summary>Плашки переехали (их тащат): подвинуть их элементы и перерисовать стрелки.</summary>
    public void Moved(IEnumerable<string> ids, StateScene scene)
    {
        foreach (string id in ids)
        {
            if (scene.State.Box(id) is not { } box || !boxViews.TryGetValue(id, out var view)) continue;
            NodeSheet.Put(view, scene.Place(box));
        }
        PaintArrows(scene);
    }

    /// <summary>Стрелка, которую ведут за мышью (в точках поля); null — убрать.</summary>
    public void Pull(Vector2? from, Vector2 to = default)
    {
        over.Clear();
        if (from is { } a && Vector2.Distance(a, to) > 2) over.Add(StateShapes.Arrow(a, to, 1, "sm-arrow-selected"));
    }
}

/// <summary>
/// Из чего рисуется поле «Аниматора»: плашка и стрелка. Всё — обычные элементы PG UI, поставленные по месту
/// (<see cref="StripShapes"/>). Мышь они не ловят: её слушает само поле.
/// </summary>
public static class StateShapes
{
    private const float W = StateLayout.Width;
    private const float H = StateLayout.Height;

    /// <summary>
    /// Плашка: состояние — прямоугольник, группа — шестиугольник (как Sub-State Machine в Unity). Цвет — по виду (стили sm-…).
    /// bar — доля полоски «играет сейчас»; null — не играет.
    /// </summary>
    public static VisualElement Box(StateBox box, Vector2 at, bool selected, float? bar)
    {
        var holder = StripShapes.Box(new Rect(at.X, at.Y, 0, 0), "gr-holder");
        string look = box.First ? "sm-first" : $"sm-{box.Look}";
        string edge = selected ? "sm-edge sm-selected" : "sm-edge";
        if (box.IsGroup)
        {
            Hexagon(holder, selected ? 3 : 1.5f, edge);
            Hexagon(holder, 0, look);
        }
        else
        {
            float grow = selected ? 3 : 1.5f;
            holder.Add(StripShapes.Box(new Rect(-grow, -grow, W + 2 * grow, H + 2 * grow), $"sm-box {edge}"));
            holder.Add(StripShapes.Box(new Rect(0, 0, W, H), $"sm-box {look}"));
        }
        if (bar is { } part) holder.Add(StripShapes.Box(new Rect(4, H - 9, (W - 8) * Math.Clamp(part, .03f, 1), 5), "sm-playing"));
        holder.Add(StripShapes.Text(new Rect(7, 0, W - 14, H), box.Name, $"sm-name {look}-text"));
        return holder;
    }

    /// <summary>Шестиугольник во всю плашку: середина-прямоугольник и два ромба по бокам. grow — на сколько он больше (обводка).</summary>
    private static void Hexagon(VisualElement holder, float grow, string classes)
    {
        float half = H / 2 + grow;
        holder.Add(StripShapes.Box(new Rect(H / 2, -grow, W - H, H + 2 * grow), classes));
        holder.Add(StripShapes.Diamond(new Vector2(H / 2, H / 2), half, classes));
        holder.Add(StripShapes.Diamond(new Vector2(W - H / 2, H / 2), half, classes));
    }

    /// <summary>Стрелка: линия и посередине до трёх наконечников-уголков — столько, сколько переходов она несёт.</summary>
    public static VisualElement Arrow(Vector2 a, Vector2 b, int count, string look)
    {
        var holder = StripShapes.Box(new Rect(0, 0, 0, 0), "gr-holder");
        string classes = $"sm-arrow {look}";
        float width = look.Length > 0 ? 3 : 2;
        holder.Add(StripShapes.Line(a, b, width, classes));
        var way = b - a;
        float length = way.Length();
        if (length < 1) return holder;
        way /= length;
        var side = new Vector2(-way.Y, way.X);
        int tips = Math.Clamp(count, 1, 3);
        for (int n = 0; n < tips; n++)
        {
            var tip = (a + b) / 2 + way * (8 + (n - (tips - 1) / 2f) * 13);
            holder.Add(StripShapes.Line(tip, tip - way * 12 + side * 7, 3, classes));
            holder.Add(StripShapes.Line(tip, tip - way * 12 - side * 7, 3, classes));
        }
        return holder;
    }
}
