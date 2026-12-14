using System.Numerics;

namespace PG.Pages;

/// <summary>Выбор с геймпада и стрелок: от одной кнопки к ближайшей в эту сторону.</summary>
public sealed class UiFocus(UiElement root)
{
    public UiElement? Now { get; private set; }

    /// <summary>
    /// Что было выбрано, когда взяли мышь, — как lastSelected у EventSystem в Unity (её 11.12: «запоминал Selectable для геймпада,
    /// если перейти на курсор»). Вернулись к геймпаду или стрелкам — выбор снова здесь, а не на первой кнопке.
    /// </summary>
    public UiElement? Remembered { get; private set; }

    /// <summary>Взяли мышь: подсветку выбора убрать, а сам выбор запомнить. clicked — по чему щёлкнули: теперь помним его.</summary>
    public void Hide(UiElement? clicked = null)
    {
        if (clicked is not null && UiControls.CanFocus(clicked)) Remembered = clicked;
        else if (Now is not null) Remembered = Now;
        Set(null);
    }

    private static readonly List<UiElement> later = [];

    /// <summary>Начать печатать в этом поле, как только страница разложится: поле только что создали (переименование в списке).</summary>
    public static void Later(UiElement field)
    {
        lock (later) later.Add(field);
    }

    /// <summary>После раскладки: взять в работу поля этой страницы, о которых просили <see cref="Later"/>.</summary>
    public void TakePending()
    {
        UiElement? mine;
        lock (later)
        {
            mine = later.LastOrDefault(Inside);
            later.RemoveAll(Inside);
        }
        if (mine is not null) Set(mine);
    }

    private bool Inside(UiElement e)
    {
        for (UiElement? up = e; up is not null; up = up.Parent)
            if (up == root) return true;
        return false;
    }

    /// <param name="why">Почему прежнее поле оставили: «Enter», «Escape» или пусто (щёлкнули в другое место).</param>
    public void Set(UiElement? e, string why = "")
    {
        if (Now == e) return;
        if (Now is { } old)
        {
            old.Focused = false;
            old.Touch();
            old.LoseFocus(why);
        }
        Now = e;
        if (e is null) return;
        e.Focused = true;
        e.Caret = e.Get("value").Length;
        e.Touch();
        UiScroll.Reveal(e);
    }

    private IEnumerable<UiElement> Choices(UiElement from)
    {
        if (from.Style.Hidden) yield break;
        if (UiControls.CanFocus(from) && from.Box is { Width: > 0, Height: > 0 }) yield return from;
        foreach (var child in from.Children)
            foreach (var one in Choices(child)) yield return one;
    }

    private readonly Stack<(UiElement Scope, UiElement? Was)> opened = new();

    /// <summary>
    /// Где сейчас можно выбирать: в последнем видимом окне с атрибутом modal (диалог, пауза), иначе на всей странице.
    /// Геймпад и стрелки из такого окна не выходят — как модальное окно у консолей.
    /// </summary>
    private UiElement Scope => root.Everyone().LastOrDefault(e => e.Attributes.ContainsKey("modal") && Shown(e)) ?? root;

    private static bool Shown(UiElement e)
    {
        for (UiElement? up = e; up is not null; up = up.Parent)
            if (up.Style.Hidden) return false;
        return e.Box is { Width: > 0, Height: > 0 };
    }

    public bool Any => Choices(Scope).Any();

    /// <summary>
    /// Выбранного уже не видно — выбора нет. Открылось модальное окно — выбор в нём, а прежний запоминается;
    /// окно закрылось — выбор возвращается туда, где был (её 11.12: «удобнее для консольного интерфейса»).
    /// </summary>
    public void Check()
    {
        var scope = Scope;
        while (opened.Count > 0 && opened.Peek().Scope != scope && !Shown(opened.Peek().Scope))
        {
            var (_, was) = opened.Pop();
            Set(was is not null && Choices(Scope).Contains(was) ? was : null);
        }
        if (scope != root && (opened.Count == 0 || opened.Peek().Scope != scope))
        {
            opened.Push((scope, Now));
            Set(null);
            First();
            return;
        }
        if (Now is { } e && !Choices(scope).Contains(e)) Set(null);
    }

    private static Vector2 Middle(UiElement e) => new(e.Box.X + e.Box.Width / 2, e.Box.Y + e.Box.Height / 2);

    public void First()
    {
        var all = Choices(Scope).ToList();
        if (Remembered is { } last && all.Contains(last))
        {
            Set(last);
            return;
        }
        if (all.Count > 0) Set(all.Find(e => e.Attributes.ContainsKey("autofocus")) ?? all[0]);
    }

    public void Move(Vector2 way)
    {
        if (Now is null)
        {
            First();
            return;
        }
        if (Explicit(Now, way) is { } chosen)
        {
            Set(chosen);
            return;
        }
        var from = Middle(Now);
        UiElement? best = null;
        float least = float.MaxValue;
        foreach (var e in Choices(Scope))
        {
            var to = Middle(e) - from;
            float along = Vector2.Dot(to, way), side = (to - way * along).Length();
            if (e == Now || along <= 1) continue;
            float cost = along + side * 3;
            if (cost < least) (best, least) = (e, cost);
        }
        if (best is not null) Set(best);
    }

    /// <summary>
    /// Сосед, заданный явно, как Navigation у Selectable в Unity: nav-down="play" — вниз к элементу с id="play".
    /// Не задан или его не видно — null, тогда ищем ближайшего по направлению.
    /// </summary>
    private UiElement? Explicit(UiElement from, Vector2 way)
    {
        var name = way.Y < 0 ? "nav-up" : way.Y > 0 ? "nav-down" : way.X < 0 ? "nav-left" : "nav-right";
        var id = from.Get(name).TrimStart('#');
        if (id.Length == 0) return null;
        // @id — сосед с холста (Button.NavUp…): у элементов холста data-entity — id объекта, имена бывают одинаковые
        var found = id[0] == '@' ? root.Everyone().FirstOrDefault(e => e.Get("data-entity") == id[1..]) : root.Everyone().FirstOrDefault(e => e.Id == id);
        return found is not null && Choices(Scope).Contains(found) ? found : null;
    }
}
