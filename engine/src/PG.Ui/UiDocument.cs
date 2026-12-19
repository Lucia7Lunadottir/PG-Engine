using System.Numerics;

namespace PG.Pages;

/// <summary>Открытая страница: раскладка, мышь, геймпад, что рисовать. Пересчитывается, только если что-то изменилось.</summary>
public sealed partial class UiDocument
{
    private readonly UiPage page;
    private readonly IUiMeasure measure;
    private readonly StyleMaker styles;
    private readonly UiMotion motion;
    private readonly UiFocus focus;
    private readonly List<UiDraw> draws = [];
    private readonly UiListPopup popup = new();
    private int popupRevision;
    private Vector2 screen, mouse;
    private int revision = -1;
    private bool moving, down;
    private UiElement? over, pressed, bar;

    // выбор сдвинули стрелками, геймпадом или кодом: подсветка под мышью снята, пока мышь стоит на месте —
    // иначе синими были бы две кнопки сразу (под мышью и выбранная)
    private bool hoverDropped;
    private Vector2? droppedAt, lastMouse;

    private void DropHover()
    {
        Mark(over, e => e.Hovered = false);
        over = null;
        hoverDropped = true;
        droppedAt = lastMouse;
    }

    public UiPage Page => page;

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
    public bool Busy => over is not null || bar is not null || popup.Field is not null;

    /// <summary>В поле печатают: буквы игре не нужны.</summary>
    public bool Typing => focus.Now is { } e && UiControls.IsText(e) || popup.Field is not null;

    /// <summary>Чей список сейчас раскрыт.</summary>
    public UiElement? OpenList => popup.Field;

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

    /// <summary>Где мышь была в последний раз (на странице).</summary>
    public Vector2 Pointer => mouse;

    /// <summary>delta — сколько секунд прошло: для плавных переходов.</summary>
    private bool resizing;

    /// <summary>Сказать элементам, чей размер после раскладки другой (GeometryChangedEvent). true — кто-то слушал.</summary>
    private static bool Resized(UiElement root)
    {
        bool told = root.TellResized();
        for (int i = 0; i < root.Children.Count; i++) told |= Resized(root.Children[i]);
        return told;
    }

    /// <summary>
    /// Сколько раз страница правда перерисовалась. Не вырос с прошлого раза — список рисования тот же, и его незачем
    /// заново переводить в текст и сравнивать (окна редактора на каждое событие спрашивают все окна разом).
    /// </summary>
    public long Painted { get; private set; }

    public IReadOnlyList<UiDraw> Draw(Vector2 size, float delta = 0)
    {
        bool changed = size != screen || revision != Root.Revision || popupRevision != popup.Revision;
        if (!changed && !moving) return draws;
        Painted++;
        if (changed)
        {
            (screen, revision) = (size, Root.Revision);
            if (page.Scaler is null) styles.Apply(Root);
            else Restyle(Root);
        }
        moving = (styles.Moves || page.Scaler is not null) && motion.Step(Root, changed ? 0 : delta);
        zoom = page.Scaler?.Invoke(size) is > 0 and var z ? z : 1;
        var inner = size / zoom;
        var layout = new UiLayout(measure, inner);
        if (page.Scaler is null) layout.Arrange(Root);
        else new RectLayout(layout, measure).Arrange(Root, inner);
        if (!resizing && Resized(Root) && revision != Root.Revision)     // кто-то рисует себя по своей ширине и перестроился: разложить заново
        {
            resizing = true;
            try
            {
                return Draw(size, delta);
            }
            finally
            {
                resizing = false;
            }
        }
        focus.TakePending();                        // поле, в котором просили сразу печатать (переименование)
        if (UiScroll.RevealPending(Root))           // только что открытое — в окно (UiScroll.RevealLater)
        {
            if (page.Scaler is null) layout.Arrange(Root);
            else new RectLayout(layout, measure).Arrange(Root, inner);
        }
        draws.Clear();
        new UiPainter(layout, inner, draws, measure).Paint(Root, zoom);
        if (page.LinearBlend)
            for (int i = 0; i < draws.Count; i++) draws[i] = draws[i] with { LinearBlend = true };
        if (popup.Field is { } list && (!Visible(list) || !Inside(list) || list.Disabled)) popup.Close();
        int below = draws.Count;
        popup.Paint(draws, inner, measure);
        for (int i = below; i < draws.Count && zoom != 1; i++)
            draws[i] = draws[i] with { Box = Zoomed(draws[i].Box), Clip = Zoomed(draws[i].Clip), FontSize = draws[i].FontSize * zoom, Soft = draws[i].Soft * zoom };
        popupRevision = popup.Revision;
        if (changed) focus.Check();
        return draws;
    }

    private float zoom = 1;

    private UiBox Zoomed(UiBox b) => new(b.X * zoom, b.Y * zoom, b.Width * zoom, b.Height * zoom);

    /// <summary>Элемент ещё на странице, а не убран вместе с родителем.</summary>
    private bool Inside(UiElement e)
    {
        while (e.Parent is { } up) e = up;
        return e == Root;
    }

    private static void Restyle(UiElement e)
    {
        if (e.Restyle is { } make) e.Target = e.Style = make(e);
        foreach (var child in e.Children) Restyle(child);
    }

    // --- мышь -------------------------------------------------------------------------------------------
    /// <summary>Верхний элемент под точкой. Сам по себе body прозрачен для щелчков.</summary>
    public UiElement? At(Vector2 at) => Under(Root, at) is { } found && found != Root ? found : null;

    /// <summary>at — в координатах родителя e; transform элемента снимается, чтобы мышь попадала туда, где его видно.</summary>
    private static UiElement? Under(UiElement e, Vector2 at)
    {
        at = UiTransform.Undo(e, at);
        if (e.Style.Hidden || (e.Style.Clips && !e.Box.Has(at))) return null;
        for (int i = e.Children.Count - 1; i >= 0; i--)
            if (Under(e.Children[i], at) is { } inner) return inner;
        if (e.Style.Ghost || e.Tag is "before" or "after") return null;
        // пустая обёртка без фона щелчков не ловит: сквозь неё видно игру
        bool solid = e.Style.Background.W > 0 || e.Style.Gradient is not null || e.Style.Image.Length > 0 || e.Text.Length > 0 || e.Tag is "button" or "progress" or "input" or "select" || e.Style.Solid || e.Attributes.ContainsKey("onclick");
        return solid && e.Box.Has(at) ? e : null;
    }

    /// <summary>Где мышь и нажата ли левая кнопка. null — мыши над игрой нет.</summary>
    public void Mouse(Vector2? where, bool held)
    {
        var at = where / zoom;
        if (popup.Field is not null && OnList(at, held)) return;
        var now = at is { } p ? At(p) : null;
        bool still = hoverDropped && where == droppedAt && !held && !down;     // выбирали стрелками, а мышь не трогали: подсветка — у выбора
        lastMouse = where;
        if (still) return;
        hoverDropped = false;
        if (now != over)
        {
            if (focus.Now is not null && !Typing) focus.Hide();        // мышь двинули — подсветка выбора прячется, выбор запомнен
            Highlight(now);
            Mark(over, e => e.Hovered = false);
            Mark(now, e => e.Hovered = true);
            over = now;
        }
        if (held && !down)
        {
            middleDown = UiKeys.Now.Middle;
            if (!middleDown) Press(now, at);
            grabbed = bar is null ? now : null;
            if (at is { } d) Point(grabbed, "down", d);
        }
        else if (held && bar is not null && at is { } to) UiScroll.Drag(bar, to.Y - mouse.Y);
        else if (held && range is not null && at is { } x) Pull(range, x);
        else if (!held && down)
        {
            if (at is { } u) Point(grabbed ?? now, "up", u);
            grabbed = null;
            if (!middleDown) Release(now);
            middleDown = false;
        }
        else if (at is { } m && m != mouse) Point(held ? grabbed : now, "move", m);
        down = held;
        if (at is { } place) mouse = place;
    }

    public void Wheel(Vector2 at, float notches)
    {
        if (popup.Has(at / zoom)) popup.Scroll(notches);
        else if (popup.Field is null && !Listening(At(at / zoom), e => e.Wheel(notches, at / zoom))) UiScroll.Wheel(Root, at / zoom, notches);
    }

    /// <summary>Зажатые Ctrl, Shift, Alt — сказать перед событием мыши, колеса или клавиши (окно редактора, игра).</summary>
    public void Modifiers(bool ctrl, bool shift, bool alt, bool middle = false) => UiKeys.Now = new UiKeys(ctrl, shift, alt, middle);

    private bool middleDown;            // нажата средняя кнопка: элемент получает события мыши (button = 2), но кнопки и поля не нажимаются

    /// <summary>Правая кнопка мыши: элемент под ней и его родители получают "context" — так открывают меню.</summary>
    public void Context(Vector2 where)
    {
        if (popup.Field is not null) return;
        var at = where / zoom;
        Point(At(at), "context", at);
    }

    /// <summary>
    /// Элемент под мышью сейчас — или null, если мышь ушла со страницы. Ищем заново, а не берём запомненный: окно могло
    /// перестроить свои строки, и прежний элемент уже не в дереве.
    /// </summary>
    private UiElement? UnderMouse() => over is null ? null : At(mouse) ?? over;

    /// <summary>Первый из элемента и его родителей, кто принял событие (колесо, клавишу). false — никто не слушает.</summary>
    private static bool Listening(UiElement? from, Func<UiElement, bool> give)
    {
        for (var e = from; e is not null; e = e.Parent)
            if (give(e)) return true;
        return false;
    }

    /// <summary>Мышь, пока список раскрыт: строки подсвечиваются, щелчок по строке выбирает, мимо — закрывает. true — мышь занята списком.</summary>
    private bool OnList(Vector2? at, bool held)
    {
        if (at is { } p) popup.Hover(p);
        if (held && !down)
        {
            if (at is { } q && popup.Pick(q) is { } value) Choose(value);
            else if (at is not { } r || !popup.Has(r)) popup.Close();       // мимо — только закрыть
        }
        down = held;
        if (at is { } place) mouse = place;
        return true;
    }

    private void Choose(string value)
    {
        if (popup.Field is not { } field) return;
        popup.Close();
        if (UiControls.SetValue(field, value)) Tell(field);
    }

    private void Press(UiElement? now, Vector2? at)
    {
        bar = at is { } p ? UiScroll.BarAt(Root, p) : null;
        if (bar is not null) return;
        pressed = now;
        Mark(pressed, e => e.Pressed = true);
        var field = Field(now);
        if (field is { Disabled: false } && UiControls.IsText(field) && UiControls.IsMixed(field))
        {
            field.Unset("mixed");                       // «—» стирается: печатают новое значение для всех
            field.Set("value", "");
        }
        if (field is { Disabled: false } && UiControls.IsText(field))
        {
            focus.Set(field);
            if (at is { } point && UiControls.IsMultiline(field)) field.Caret = UiPainter.CaretAt(field, point, measure, screen);     // курсор — куда щёлкнули
        }
        else focus.Hide(Choosable(now));                    // щёлкнули по кнопке — геймпад потом продолжит с неё
        range = field is not null && UiControls.IsRange(field) ? field : null;
        if (range is not null && at is { } x) Pull(range, x);
    }

    private UiElement? range, grabbed;

    /// <summary>Сказать элементу и его родителям, что делает мышь.</summary>
    private static void Point(UiElement? from, string kind, Vector2 at)
    {
        for (var e = from; e is not null; e = e.Parent) e.Point(kind, at);
    }

    /// <summary>Нажали на полоску или ручку, а поле — вокруг них.</summary>
    private static UiElement? Field(UiElement? e)
    {
        while (e is not null && e.Tag is not ("input" or "select")) e = e.Parent;
        return e;
    }

    private void Pull(UiElement slider, Vector2 at)
    {
        at = UiTransform.Local(slider, at);
        if (!slider.Disabled && UiControls.SetPart(slider, (at.X - slider.Box.X - 9) / Math.Max(1, slider.Box.Width - 18)))
            Tell(slider);
    }

    private void Release(UiElement? now)
    {
        bar = range = null;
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

    private const string ShowAttribute = "data-show";

    /// <summary>
    /// Вкладка без кода: &lt;button data-show="#sound"&gt; показывает элемент #sound. Её соседи в ряду tabs со своим
    /// data-show прячут свои, текущая получает класс selected — и от мыши, и от бамперов.
    /// </summary>
    private void ShowTab(UiElement tab)
    {
        var bar = tab.Parent;
        while (bar is not null && !bar.Attributes.ContainsKey("tabs")) bar = bar.Parent;
        var row = bar?.Everyone().Where(e => e.Get(ShowAttribute).Length > 0).ToList() ?? [tab];
        foreach (var other in row)
        {
            other.SetClass("selected", other == tab);
            if (Root.Find(other.Get(ShowAttribute)) is not { } panel) continue;
            if (other == tab) panel.RemoveStyle("display");
            else panel.SetStyle("display", "none");
        }
    }

    private void Click(UiElement? from)
    {
        MarkTab(from);
        if (Field(from) is { Disabled: false } field) Use(field);
        for (var e = from; e is not null; e = e.Parent)
            if (!e.Disabled && e.Get(ShowAttribute).Length > 0)
            {
                ShowTab(e);
                break;
            }
        for (var e = from; e is not null; e = e.Parent)
        {
            if (e.Disabled) return;
            e.Click();
            Clicked?.Invoke(e);
        }
    }

    // --- мост к настоящим виджетам редактора (UiWidgets) --------------------------------------------------
    /// <summary>Поле поменяли в виджете редактора: как будто здесь.</summary>
    public void Set(UiElement e, string value)
    {
        if (e.Disabled) return;
        if (UiControls.IsCheck(e))
        {
            e.Unset("mixed");
            if (value == "true") e.Set("checked", "");
            else e.Unset("checked");
        }
        else e.Set("value", value);
        Tell(e);
    }

    /// <summary>Нажали кнопку в виджете редактора.</summary>
    public void Press(UiElement e) => Click(e);

    /// <summary>Галочка переключилась, список пролистнулся.</summary>
    private void Use(UiElement e)
    {
        if (UiControls.IsCheck(e))
        {
            if (UiControls.IsMixed(e))                  // «—» у галочки: щелчок ставит её всем
            {
                e.Unset("mixed");
                e.Unset("checked");
            }
            UiControls.Toggle(e);
            Tell(e);
        }
        else if (UiControls.DropsDown(e)) popup.Show(e);
        else if (UiControls.IsList(e))
            Turn(e, UiTransform.Local(e, mouse).X < e.Box.X + e.Box.Width / 2 && over is not null ? -1 : 1);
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
        if (popup.Field is not null)
        {
            if (way.Y != 0) popup.Key(way.Y < 0 ? "Up" : "Down");
            return;
        }
        if (focus.Now is { } e && way.X != 0 && Turn(e, Math.Sign(way.X))) return;
        var was = focus.Now;
        focus.Move(way);
        if (focus.Now != was)
        {
            Highlight(focus.Now);
            DropHover();
        }
    }

    public void FocusFirst() => focus.First();

    /// <summary>Выбрать элемент, как Selectable.Select() в Unity: геймпад и стрелки продолжат с него.</summary>
    public void Choose(UiElement e)
    {
        focus.Set(e, "code");
        DropHover();
    }

    /// <summary>Нажали «выбрать».</summary>
    public void Submit()
    {
        if (popup.Field is not null)
        {
            Key("Enter");
            return;
        }
        if (focus.Now is { } e) Click(e);
    }

    public void Type(string text)
    {
        if (popup.Field is not null)
        {
            popup.Type(text);
            return;
        }
        if (Typing)
        {
            if (UiControls.Type(focus.Now!, text)) Tell(focus.Now!);
            return;
        }
        Listening(UnderMouse(), e => e.Press(text));        // не печатают: буква — клавиша для элемента под мышью (S — разрезать клип)
    }

    public void Key(string key)
    {
        if (popup.Field is not null)
        {
            if (popup.Key(key) is { } value) Choose(value);
            return;
        }
        if (!Typing)
        {
            Listening(UnderMouse(), e => e.Press(key));     // Delete, стрелки — элементу под мышью
            return;
        }
        if (key == "Enter" && UiControls.IsMultiline(focus.Now!))      // в многострочном поле Enter — новая строка; закончить — Escape или щелчок мимо
        {
            if (UiControls.NewLine(focus.Now!)) Tell(focus.Now!);
        }
        else if (key is "Enter" or "Escape") focus.Set(null, key);
        else if (UiControls.Press(focus.Now!, key)) Tell(focus.Now!);
    }

    /// <summary>Кнопка (или её родитель), которую можно выбрать с геймпада.</summary>
    private static UiElement? Choosable(UiElement? e)
    {
        for (; e is not null; e = e.Parent)
            if (UiControls.CanFocus(e)) return e;
        return null;
    }
}
