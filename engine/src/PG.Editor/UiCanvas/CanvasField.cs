using System.Globalization;
using System.Numerics;
using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>
/// Поле холста — элемент PG UI: показывает картинку холста (её разложил движок, как в игре) с пометками поверх и слушает
/// мышь. Сам сцену не правит: говорит событиями, что сделали, а записывает окно (<see cref="CanvasWindow"/>) через редактор.
/// <para>
/// Левая кнопка: по ручке — растянуть, по элементу — выделить и тащить, по пустому — рамка выделения (с Ctrl или Shift —
/// добавить). Средняя кнопка — двигать вид, колесо — масштаб. Стрелки двигают выделенное на точку (с Shift — на десять),
/// F — показать холст целиком. Картинку из «Проекта» или из файлового менеджера можно бросить на холст.
/// </para>
/// </summary>
public sealed class CanvasField : VisualElement, IDropPlace
{
    private static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".bmp", ".tga"];

    private readonly VisualElement sheet = new();
    private readonly PictureElement picture = new();
    private CanvasGesture? gesture;
    private Vector2 fitted;
    private int drags;

    public CanvasField()
    {
        AddToClassList("cv-field");
        sheet.AddToClassList("cv-sheet");
        picture.style.position = Position.Absolute;
        sheet.Add(picture);
        Add(sheet);
        Add(Marks);
        RegisterCallback<PointerDownEvent>(Down);
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) gesture?.Move(e.localPosition, e.ctrlKey, e.shiftKey); });
        RegisterCallback<PointerUpEvent>(e => Up(e.localPosition));
        RegisterCallback<WheelEvent>(e => Wheel(e.delta, e.localPosition));
        RegisterCallback<KeyDownEvent>(e => Key(e.key, e.shiftKey));
        RegisterCallback<GeometryChangedEvent>(_ => Fit());
    }

    public FieldView View { get; } = new();
    public CanvasScene Scene { get; } = new();
    public CanvasMarks Marks { get; } = new();

    /// <summary>Выделили элементы.</summary>
    public event Action<IReadOnlyList<string>>? Selected;

    /// <summary>Элементы поставили в новые рамки (точки холста); метка — движения одного перетаскивания: одна отмена.</summary>
    public event Action<IReadOnlyDictionary<string, Rect>, string>? Placed;

    /// <summary>Элемент группы отпустили в этой точке холста: он встаёт в порядке группы по месту.</summary>
    public event Action<string, Vector2>? Reordered;

    /// <summary>На холст бросили файл картинки: полный путь и точка холста.</summary>
    public event Action<string, Vector2>? PictureDropped;

    /// <summary>Показать холст, как его прислал редактор. Идущее перетаскивание не прерывается: его правки и приходят сюда.</summary>
    public void Show(CanvasState state)
    {
        bool resized = state.Size != Scene.State.Size || state.Canvas != Scene.State.Canvas;
        Scene.Show(state);
        picture.Node.SetStyle("width", Px(state.Size.X));
        picture.Node.SetStyle("height", Px(state.Size.Y));
        picture.Show(Scene.Open ? state.Draws : []);
        if (resized) fitted = default;
        Fit();
    }

    private static string Px(float value) => value.ToString("0.###", CultureInfo.InvariantCulture) + "px";

    private static string N(float value) => value.ToString("0.#####", CultureInfo.InvariantCulture);

    /// <summary>Показать холст целиком — один раз на каждый размер окна и холста; дальше вид двигает она сама.</summary>
    private void Fit()
    {
        var size = new Vector2(layout.width, layout.height);
        if (size.X < 2 || size == fitted)
        {
            Repaint();
            return;
        }
        fitted = size;
        FitNow();
    }

    /// <summary>Клавиша F: холст целиком, с полями вокруг.</summary>
    public void FitNow()
    {
        var screen = Scene.Screen;
        var around = new Rect(-60, -60, screen.width + 120, screen.height + 120);
        View.Fit(around, new Vector2(layout.width, layout.height), .02f, 4, new Vector2(screen.width / 2, screen.height / 2));
        ViewChanged();
    }

    /// <summary>Вид сдвинули или увеличили: лист с картинкой переезжает целиком, пометки рисуются заново.</summary>
    public void ViewChanged()
    {
        sheet.Node.SetStyle("transform", $"translate({N(View.Pan.X)}px, {N(View.Pan.Y)}px) scale({N(View.Zoom)})");
        Repaint();
    }

    public void Repaint() => Marks.Paint(Scene, View);

    // --- что жесты говорят окну ---------------------------------------------------------------------

    /// <summary>Выделить: more (Ctrl или Shift) — добавить к выделенному, а уже выделенное из ids — снять.</summary>
    public void Pick(IReadOnlyList<string> ids, bool more)
    {
        IReadOnlyList<string> old = more ? Scene.State.Chosen : [];
        List<string> now = [.. old.Where(id => !ids.Contains(id)), .. ids.Where(id => !old.Contains(id))];
        if (!now.SequenceEqual(Scene.State.Chosen)) Selected?.Invoke(now);
    }

    public void Put(IReadOnlyDictionary<string, Rect> boxes, string merge) => Placed?.Invoke(boxes, merge);

    public void Reorder(string id, Vector2 at) => Reordered?.Invoke(id, at);

    /// <summary>Метка следующего перетаскивания: его движения — одна отмена.</summary>
    public string NextDrag() => $"drag{++drags}";

    // --- мышь и клавиши -----------------------------------------------------------------------------

    private void Down(PointerDownEvent e)
    {
        var at = e.localPosition;
        if (e.button == 2)
        {
            gesture = new PanCanvas(this, at);
            return;
        }
        if (e.button != 0 || !Scene.Open) return;
        if (HandleAt(at) is { } handle)
        {
            gesture = new StretchElement(this, at, Scene.Stretched!, handle);
            return;
        }
        bool more = e.ctrlKey || e.shiftKey;
        var under = Scene.At(View.ToField(at));
        bool inside = under.Any(Scene.State.Chosen.Contains);
        if (!inside) Pick([.. under.Take(1)], more);            // внутри выделенного сначала дают потянуть
        gesture = under.Count == 0 ? new BandSelect(this, at, more) : new MoveElements(this, at, under, more, inside);
    }

    /// <summary>Ручка единственного выделенного элемента под точкой окна; null — не попали.</summary>
    private Vector2? HandleAt(Vector2 at)
    {
        if (Scene.Stretched is not { } one || !Scene.State.Boxes.TryGetValue(one, out var box)) return null;
        foreach (var handle in CanvasMarks.Handles)
        {
            var grip = CanvasMarks.Handle(box, handle, View);
            if (at.X >= grip.x && at.X <= grip.xMax && at.Y >= grip.y && at.Y <= grip.yMax) return handle;
        }
        return null;
    }

    private void Up(Vector2 at)
    {
        var done = gesture;
        gesture = null;
        done?.Up(at);
    }

    private void Wheel(float notches, Vector2 at)
    {
        View.ZoomAt(notches, at);
        ViewChanged();
    }

    private void Key(string key, bool shift)
    {
        float step = shift ? 10 : 1;
        Vector2? way = key switch
        {
            "Left" => new Vector2(-step, 0),
            "Right" => new Vector2(step, 0),
            "Up" => new Vector2(0, -step),
            "Down" => new Vector2(0, step),
            _ => null,
        };
        if (key is "f" or "а" or "F" or "А") FitNow();
        if (way is not { } by || Scene.State.Movable.Count == 0) return;
        var boxes = Scene.State.Movable.ToDictionary(id => id, id => Scene.State.Boxes[id]);
        Put(boxes.ToDictionary(b => b.Key, b => new Rect(b.Value.x + by.X, b.Value.y + by.Y, b.Value.width, b.Value.height)), "nudge" + string.Join(',', boxes.Keys));
    }

    public bool Drop(Vector2 at, IReadOnlyList<string> files)
    {
        string? file = files.FirstOrDefault(path => Pictures.Contains(Path.GetExtension(path).ToLowerInvariant()));
        if (file is null || !Scene.Open) return false;
        var local = at - new Vector2(layout.x, layout.y);
        PictureDropped?.Invoke(file, View.ToField(local));
        return true;
    }
}
