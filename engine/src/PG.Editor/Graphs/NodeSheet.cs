using System.Globalization;
using System.Numerics;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Лист поля узлов: всё лежит в одном элементе, который сдвигается и увеличивается целиком (transform), — двигать вид
/// и крутить колесо, не перерисовывая узлы. Поверх листа, в точках окна, — рамка выделения. Слои кладёт рисовальщик поля.
/// </summary>
public sealed class NodeSheet
{
    private readonly GraphLayout layout;
    private readonly VisualElement sheet = Layer();
    private readonly VisualElement band = StripShapes.Box(new Rect(0, 0, 0, 0), "gr-band");

    /// <summary>layers — слои снизу вверх.</summary>
    public NodeSheet(GraphLayout layout, VisualElement field, params VisualElement[] layers)
    {
        this.layout = layout;
        foreach (var layer in layers)
            sheet.Add(layer);
        field.Add(sheet);
        field.Add(band);
        band.style.display = DisplayStyle.None;
        View();
    }

    /// <summary>Пустой слой листа.</summary>
    public static VisualElement Layer() => StripShapes.Box(new Rect(0, 0, 0, 0), "gr-holder");

    /// <summary>Число для стиля: точка, не больше трёх знаков.</summary>
    public static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Переставить элемент узла на листе (его тащат): только место, без перерисовки.</summary>
    public static void Put(VisualElement view, Vector2 at)
    {
        view.Node.SetStyle("left", Number(at.X) + "px");
        view.Node.SetStyle("top", Number(at.Y) + "px");
    }

    /// <summary>Вид сдвинули или увеличили: лист переезжает целиком.</summary>
    public void View()
    {
        string move = $"translate({Number(layout.Pan.X)}px, {Number(layout.Pan.Y)}px)";
        string scale = $"scale({Number(layout.Zoom)})";
        sheet.Node.SetStyle("transform", $"{move} {scale}");
    }

    /// <summary>Рамка выделения в точках окна; null — убрать.</summary>
    public void Band(Rect? box)
    {
        band.style.display = box is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (box is { } shown) StripShapes.Place(band, shown);
    }
}
