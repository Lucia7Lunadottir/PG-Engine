using PG.Editor.Timeline;
using PG.Editor.UiCanvas;
using PG.UIElements;

namespace PG.Editor.PageDesigner;

/// <summary>
/// Пометки поверх картинки страницы: рамка экрана, рамки пустышек и родителя выделенного (их иначе не видно), рамка
/// выделенного с ручками — или его «тень», пока его тащат, — и полоска, куда он встанет. В точках окна: линии тонкие
/// при любом масштабе. Ручки и рамки — те же, что у холста (<see cref="CanvasMarks"/>).
/// </summary>
public sealed class PageMarks : VisualElement
{
    public PageMarks() => AddToClassList("cv-marks");

    /// <summary>Где сейчас выделенный, пока его тащат или растягивают (точки страницы); null — он на своём месте.</summary>
    public Rect? Ghost { get; set; }

    /// <summary>Полоска, куда встанет элемент списка; null — её нет.</summary>
    public Rect? Drop { get; set; }

    public void Paint(PageScene scene, FieldView view)
    {
        Clear();
        if (!scene.Open) return;
        var state = scene.State;
        Add(StripShapes.Box(CanvasMarks.OnScreen(scene.Screen, view), "cv-frame"));
        int parent = state.Chosen?.Parent ?? -1;
        for (int i = 1; i < state.Elements.Count; i++)
        {
            var element = state.Elements[i];
            if (!element.Hidden && (i == parent || element.Bare)) Add(StripShapes.Box(CanvasMarks.OnScreen(element.Box, view), "cv-plain"));
        }
        if (Drop is { } drop) Add(StripShapes.Box(CanvasMarks.OnScreen(drop, view), "cv-drop"));
        if ((Ghost ?? state.Chosen?.Box) is not { } box) return;
        Add(StripShapes.Box(CanvasMarks.OnScreen(box, view), "cv-chosen"));
        foreach (var handle in CanvasMarks.Handles) Add(StripShapes.Box(CanvasMarks.Handle(box, handle, view), "cv-handle"));
    }
}
