using System.Numerics;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>
/// Пометки поверх картинки холста: рамка экрана, рамки пустышек, рамки выделенных с ручками, направляющие прилипания
/// и рамка выделения. Рисуются в точках окна, а не холста: линии остаются тонкими при любом масштабе.
/// </summary>
public sealed class CanvasMarks : VisualElement
{
    /// <summary>Сторона ручки в точках окна.</summary>
    public const float Grip = 10;

    /// <summary>Ручки: доли ширины и высоты рамки (углы и середины сторон).</summary>
    public static readonly Vector2[] Handles = [new(0, 0), new(0, .5f), new(0, 1), new(.5f, 0), new(.5f, 1), new(1, 0), new(1, .5f), new(1, 1)];

    public CanvasMarks() => AddToClassList("cv-marks");

    /// <summary>Направляющие прилипания, пока элемент тащат.</summary>
    public IReadOnlyList<SnapGuide> Guides { get; set; } = [];

    /// <summary>Рамка выделения в точках холста; null — её нет.</summary>
    public Rect? Band { get; set; }

    /// <summary>Рамка холста на экране при этом виде.</summary>
    public static Rect OnScreen(Rect box, FieldView view)
    {
        var corner = view.ToScreen(new Vector2(box.x, box.y));
        return new Rect(corner.X, corner.Y, box.width * view.Zoom, box.height * view.Zoom);
    }

    /// <summary>Где на экране ручка рамки.</summary>
    public static Rect Handle(Rect box, Vector2 handle, FieldView view)
    {
        var on = OnScreen(box, view);
        return new Rect(on.x + on.width * handle.X - Grip / 2, on.y + on.height * handle.Y - Grip / 2, Grip, Grip);
    }

    public void Paint(CanvasScene scene, FieldView view)
    {
        Clear();
        if (!scene.Open) return;
        var state = scene.State;
        Add(StripShapes.Box(OnScreen(scene.Screen, view), "cv-frame"));
        foreach (string id in state.Plain) Add(StripShapes.Box(OnScreen(state.Boxes[id], view), "cv-plain"));
        foreach (string id in state.Chosen.Where(state.Boxes.ContainsKey)) Add(StripShapes.Box(OnScreen(state.Boxes[id], view), "cv-chosen"));
        if (scene.Stretched is { } one && state.Boxes.TryGetValue(one, out var box))
            foreach (var handle in Handles) Add(StripShapes.Box(Handle(box, handle, view), "cv-handle"));
        var screen = OnScreen(new Rect(-state.Size.X, -state.Size.Y, 3 * state.Size.X, 3 * state.Size.Y), view);
        foreach (var guide in Guides)
        {
            float at = guide.Vertical ? view.ToScreen(new Vector2(guide.At, 0)).X : view.ToScreen(new Vector2(0, guide.At)).Y;
            Add(StripShapes.Box(guide.Vertical ? new Rect(at, screen.y, 1, screen.height) : new Rect(screen.x, at, screen.width, 1), "cv-guide"));
        }
        if (Band is { } band) Add(StripShapes.Box(OnScreen(band, view), "cv-band"));
    }
}
