using System.Numerics;

namespace PG.Pages;

/// <summary>Открытая страница: раскладка, мышь, геймпад, что рисовать. Пересчитывается, только если что-то изменилось.</summary>
public sealed class UiDocument
{
    private readonly UiPage page;
    private readonly IUiMeasure measure;
    private readonly StyleMaker styles;
    private readonly UiMotion motion;
    private readonly UiFocus focus;
    private readonly List<UiDraw> draws = [];
    private Vector2 screen, mouse;
    private int revision = -1;
    private bool moving, down;
    private UiElement? over, pressed, bar;

    public UiDocument(UiPage page, IUiMeasure measure)
    {
        (this.page, this.measure) = (page, measure);
        (styles, motion, focus) = (new StyleMaker(page.Rules), new UiMotion(page.Animations), new UiFocus(page.Root));
    }

    public UiElement Root => page.Root;

    /// <summary>Нажали на элемент.</summary>
    public event Action<UiElement>? Clicked;

    /// <summary>Игрок поменял значение поля.</summary>
    public event Action<UiElement, string>? Changed;

    /// <summary>Мышь над чем-то видимым: игре этот щелчок не нужен.</summary>
    public bool Busy => over is not null || bar is not null;

    /// <summary>В поле печатают: буквы игре не нужны.</summary>
    public bool Typing => focus.Now is { } e && UiControls.IsText(e);

    /// <summary>Есть что выбирать с геймпада.</summary>
    public bool CanNavigate => focus.Any;

    /// <summary>На странице сказано, с какой кнопки начать (autofocus): это меню.</summary>
    public bool IsMenu => Root.Everyone().Any(e => e.Attributes.ContainsKey("autofocus") && Visible(e));

    private static bool Visible(UiElement? e)
    {
        for (; e is not null; e = e.Parent)
            if (e.Style.Hidden) return false;
        return true;
    }

    public UiElement? Focused => focus.Now;

    /// <summary>delta — сколько секунд прошло: для плавных переходов.</summary>
    public IReadOnlyList<UiDraw> Draw(Vector2 size, float delta = 0)
    {
        bool changed = size != screen || revision != Root.Revision;
        if (!changed && !moving) return draws;
        if (changed)
        {
            (screen, revision) = (size, Root.Revision);
            styles.Apply(Root);
        }
        moving = styles.Moves && motion.Step(Root, changed ? 0 : delta);
        var layout = new UiLayout(measure, size);
        layout.Arrange(Root);
        draws.Clear();
        new UiPainter(layout, size, draws).Paint(Root);
        if (changed) focus.Check();
        return draws;
    }

    // --- мышь -------------------------------------------------------------------------------------------
    /// <summary>Верхний элемент под точкой. Сам по себе body прозрачен для щелчков.</summary>
    public UiElement? At(Vector2 at) => Under(Root, at) is { } found && found != Root ? found : null;

    private static UiElement? Under(UiElement e, Vector2 at)
    {
        if (e.Style.Hidden || (e.Style.Clips && !e.Box.Has(at))) return null;
        for (int i = e.Children.Count - 1; i >= 0; i--)
            if (Under(e.Children[i], at) is { } inner) return inner;
        if (e.Style.Ghost || e.Tag is "before" or "after") return null;
        // пустая обёртка без фона щелчков не ловит: сквозь неё видно игру
        bool solid = e.Style.Background.W > 0 || e.Style.Gradient is not null || e.Style.Image.Length > 0 || e.Text.Length > 0 || e.Tag is "button" or "progress" or "input" or "select" || e.Attributes.ContainsKey("onclick");
        return solid && e.Box.Has(at) ? e : null;
    }

    /// <summary>Где мышь и нажата ли левая кнопка. null — мыши над игрой нет.</summary>
    public void Mouse(Vector2? at, bool held)
    {
        var now = at is { } p ? At(p) : null;
        if (now != over)
        {
            Mark(over, e => e.Hovered = false);
            Mark(now, e => e.Hovered = true);
            over = now;
        }
        if (held && !down) Press(now, at);
        else if (held && bar is not null && at is { } to) UiScroll.Drag(bar, to.Y - mouse.Y);
        else if (held && pressed is not null && UiControls.IsRange(pressed) && at is { } x) Pull(pressed, x);
        else if (!held && down) Release(now);
        down = held;
        if (at is { } place) mouse = place;
    }

    public void Wheel(Vector2 at, float notches) => UiScroll.Wheel(Root, at, notches);

    private void Press(UiElement? now, Vector2? at)
    {
        bar = at is { } p ? UiScroll.BarAt(Root, p) : null;
        if (bar is not null) return;
        pressed = now;
        Mark(pressed, e => e.Pressed = true);
        focus.Set(now is not null && UiControls.IsText(now) && !now.Disabled ? now : null);
        if (now is not null && UiControls.IsRange(now) && at is { } x) Pull(now, x);
    }

    private void Pull(UiElement range, Vector2 at)
    {
        if (!range.Disabled && UiControls.SetPart(range, (at.X - range.Box.X - 9) / Math.Max(1, range.Box.Width - 18))) Tell(range);
    }

    private void Release(UiElement? now)
    {
        bar = null;
        Mark(pressed, e => e.Pressed = false);
        if (pressed is not null && now is not null) Click(Common(pressed, now));
        pressed = null;
    }

    /// <summary>Нажали на надпись, отпустили на кнопке вокруг неё: нажата кнопка.</summary>
    private static UiElement? Common(UiElement a, UiElement b)
    {
        for (UiElement? up = a; up is not null; up = up.Parent)
            for (UiElement? other = b; other is not null; other = other.Parent)
                if (up == other) return up;
        return null;
    }

    private void Click(UiElement? from)
    {
        if (from is { Disabled: false }) Use(from);
        for (var e = from; e is not null; e = e.Parent)
        {
            if (e.Disabled) return;
            e.Click();
            Clicked?.Invoke(e);
        }
    }

    /// <summary>Галочка переключилась, список пролистнулся.</summary>
    private void Use(UiElement e)
    {
        if (UiControls.IsCheck(e))
        {
            UiControls.Toggle(e);
            Tell(e);
        }
        else if (UiControls.IsList(e)) Turn(e, mouse.X < e.Box.X + e.Box.Width / 2 && over == e ? -1 : 1);
    }

    private bool Turn(UiElement e, int way)
    {
        bool mine = UiControls.Turn(e, way, out bool changed);
        if (changed) Tell(e);
        return mine;
    }

    private void Tell(UiElement e)
    {
        var value = UiControls.IsCheck(e) ? e.Attributes.ContainsKey("checked") ? "true" : "false" : e.Get("value");
        e.Change(value);
        Changed?.Invoke(e, value);
    }

    private static void Mark(UiElement? from, Action<UiElement> set)
    {
        for (var e = from; e is not null; e = e.Parent) set(e);
        from?.Touch();
    }

    // --- геймпад и клавиатура -----------------------------------------------------------------------------
    /// <summary>Стрелка или стик: (0, 1) — вниз.</summary>
    public void Navigate(Vector2 way)
    {
        if (focus.Now is { } e && way.X != 0 && Turn(e, Math.Sign(way.X))) return;
        focus.Move(way);
    }

    public void FocusFirst() => focus.First();

    /// <summary>Нажали «выбрать».</summary>
    public void Submit()
    {
        if (focus.Now is { } e) Click(e);
    }

    public void Type(string text)
    {
        if (Typing && UiControls.Type(focus.Now!, text)) Tell(focus.Now!);
    }

    public void Key(string key)
    {
        if (!Typing) return;
        if (key is "Enter" or "Escape") focus.Set(null);
        else if (UiControls.Press(focus.Now!, key)) Tell(focus.Now!);
    }
}
