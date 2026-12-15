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
public sealed class CanvasField : PictureField, IDropPlace
{
    private static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".bmp", ".tga"];

    private int drags;

    public CanvasField()
    {
        Add(Marks);
        RegisterCallback<KeyDownEvent>(e => Key(e.key, e.shiftKey));
    }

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
        ShowPicture(Scene.Open ? state.Draws : [], state.Size, resized);
    }

    public override void Repaint() => Marks.Paint(Scene, View);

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

    protected override void Down(Vector2 at, bool ctrl, bool shift, bool alt)
    {
        if (!Scene.Open) return;
        if (HandleAt(at) is { } handle)
        {
            Gesture = new StretchElement(this, at, Scene.Stretched!, handle);
            return;
        }
        bool more = ctrl || shift;
        var under = Scene.At(View.ToField(at));
        bool inside = under.Any(Scene.State.Chosen.Contains);
        if (!inside) Pick([.. under.Take(1)], more);            // внутри выделенного сначала дают потянуть
        Gesture = under.Count == 0 ? new BandSelect(this, at, more) : new MoveElements(this, at, under, more, inside);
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
