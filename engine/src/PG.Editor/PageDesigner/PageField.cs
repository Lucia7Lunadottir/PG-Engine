using System.Numerics;
using PG.Editor.UiCanvas;
using PG.UIElements;

namespace PG.Editor.PageDesigner;

/// <summary>
/// Поле страницы HTML — элемент PG UI: показывает картинку страницы (её разложил движок, как в игре) с пометками поверх
/// и слушает мышь. Сам текст HTML не правит: говорит событиями, что сделали, а записывает окно через редактор.
/// <para>
/// Левая кнопка: по ручке — растянуть, по элементу — выделить и тащить (свободный встаёт на новое место, элемент списка
/// переставляется среди соседей). Двойной щелчок — править надпись. Delete — убрать, Ctrl+D — дублировать, Esc — выделить
/// родителя, стрелки двигают свободный элемент на точку (с Shift — на десять), F — показать страницу целиком.
/// </para>
/// </summary>
public sealed class PageField : PictureField
{
    private const int DoubleClickMs = 400;

    private long lastClick;
    private int lastClicked = -1;

    public PageField()
    {
        Add(Marks);
        RegisterCallback<KeyDownEvent>(e => Key(e.key, e.ctrlKey, e.shiftKey));
    }

    public PageScene Scene { get; } = new();
    public PageMarks Marks { get; } = new();

    protected override float Around => 40;

    /// <summary>Выделили элемент по номеру; -1 — сняли выделение.</summary>
    public event Action<int>? Picked;

    /// <summary>Свободный элемент поставили в эту рамку (точки страницы); метка — правки подряд: одна отмена.</summary>
    public event Action<Rect, string>? Put;

    /// <summary>Элемент растянули за ручку: новая рамка и ручка (доли рамки).</summary>
    public event Action<Rect, Vector2>? Resized;

    /// <summary>Выделенный элемент переставили к элементу с этим номером: above или below.</summary>
    public event Action<int, string>? MovedTo;

    public event Action? RemoveWanted;

    public event Action? DuplicateWanted;

    /// <summary>Двойной щелчок по элементу с надписью: её хотят править.</summary>
    public event Action? TextWanted;

    /// <summary>Показать страницу, как её прислал редактор.</summary>
    public void Show(PageState state)
    {
        bool resized = state.Screen != Scene.State.Screen || state.File != Scene.State.File;
        Scene.Show(state);
        ShowPicture(Scene.Open ? state.Draws : [], state.Screen, resized);
    }

    public override void Repaint() => Marks.Paint(Scene, View);

    public void TellPut(Rect box, string merge) => Put?.Invoke(box, merge);

    public void TellResized(Rect box, Vector2 handle) => Resized?.Invoke(box, handle);

    public void TellMoved(int target, string where) => MovedTo?.Invoke(target, where);

    protected override void Down(Vector2 at, bool ctrl, bool shift, bool alt)
    {
        if (!Scene.Open) return;
        var chosen = Scene.State.Chosen;
        if (chosen is not null && HandleAt(chosen.Box, at) is { } handle)
        {
            Gesture = new StretchPageElement(this, at, chosen.Box, handle);
            return;
        }
        var point = View.ToField(at);
        int found = Scene.At(point);
        // с Alt щелчок внутри выделенного не сбрасывает его: так тащат родителя, не попадая в его детей
        bool keep = alt && chosen is not null && Has(chosen.Box, point);
        if (!keep && found != Scene.State.Selected) Picked?.Invoke(found);
        if (Scene.State.Chosen is { } now) Gesture = new MovePageElement(this, at, now.Box, now.Absolute);
    }

    /// <summary>По выделенному щёлкнули, не сдвинув мышь. Второй такой щелчок подряд — двойной: править надпись.</summary>
    public void Clicked()
    {
        if (Twice(Scene.State.Selected)) TextWanted?.Invoke();
    }

    private static bool Has(Rect box, Vector2 point) => point.X >= box.x && point.X < box.xMax && point.Y >= box.y && point.Y < box.yMax;

    /// <summary>Второй щелчок по тому же элементу подряд. Перетаскивание щелчком не считается.</summary>
    private bool Twice(int index)
    {
        long now = Environment.TickCount64;
        bool twice = index > 0 && index == lastClicked && now - lastClick <= DoubleClickMs;
        lastClicked = twice ? -1 : index;
        lastClick = now;
        return twice;
    }

    /// <summary>Ручка выделенного элемента под точкой окна; null — не попали.</summary>
    private Vector2? HandleAt(Rect box, Vector2 at)
    {
        foreach (var handle in CanvasMarks.Handles)
        {
            var grip = CanvasMarks.Handle(box, handle, View);
            if (at.X >= grip.x && at.X <= grip.xMax && at.Y >= grip.y && at.Y <= grip.yMax) return handle;
        }
        return null;
    }

    private void Key(string key, bool ctrl, bool shift)
    {
        var chosen = Scene.State.Chosen;
        if (key is "f" or "а" or "F" or "А") FitNow();
        if (chosen is null) return;
        if (key == "Delete") RemoveWanted?.Invoke();
        else if (ctrl && key is "d" or "в" or "D" or "В") DuplicateWanted?.Invoke();
        else if (key == "Escape") Picked?.Invoke(Scene.Real(chosen.Parent));
        else if (chosen.Absolute && Step(key, shift ? 10 : 1) is { } way)
            Put?.Invoke(new Rect(chosen.Box.x + way.X, chosen.Box.y + way.Y, chosen.Box.width, chosen.Box.height), $"nudge{Scene.State.Selected}");
    }

    private static Vector2? Step(string key, float step) => key switch
    {
        "Left" => new Vector2(-step, 0),
        "Right" => new Vector2(step, 0),
        "Up" => new Vector2(0, -step),
        "Down" => new Vector2(0, step),
        _ => null,
    };
}
