namespace PG.Pages;

/// <summary>
/// Консольное управление страницей (её 11.12: «улучшенная интеграция с геймпадом UI и клавиатурой, чтобы проще делать консольный
/// интерфейс»): «Назад» и вкладки. Выбор стрелками и модальные окна — UiFocus, кнопки геймпада — PG.EditorHost/Play/UiPad.
/// </summary>
public sealed partial class UiDocument
{
    /// <summary>Нажали «Назад», и на странице нашёлся onback: элемент, чей onback вызвать.</summary>
    public event Action<UiElement>? BackPressed;

    /// <summary>Кнопку подсветили: навели мышью или выбрали геймпадом и стрелками (звук наведения у Button).</summary>
    public event Action<UiElement>? Highlighted;

    private UiElement? lit;

    /// <summary>Подсветили кнопку, внутри которой e. Та же кнопка (мышь перешла на её надпись) — второй раз не звучит.</summary>
    private void Highlight(UiElement? e)
    {
        for (; e is not null && !UiControls.CanFocus(e); e = e.Parent) { }
        if (e == lit) return;
        lit = e;
        if (e is not null) Highlighted?.Invoke(e);
    }

    /// <summary>
    /// «Назад» (B на Xbox, ○ на PlayStation, Esc). Открыт выпадающий список — закрыть его. Иначе — onback у выбранного
    /// элемента или его родителей, а если их нет — у последнего видимого окна с onback (открытое меню, диалог).
    /// false — «Назад» тут нечего делать: пусть услышит игра (например, открыть меню паузы).
    /// </summary>
    /// <summary>Есть ли тут кому принять «Назад» (то же, что проверит Back, но ничего не вызывает).</summary>
    public bool CanBack()
    {
        if (popup.Field is not null) return true;
        for (var e = focus.Now; e is not null; e = e.Parent)
            if (e.Attributes.ContainsKey("onback")) return true;
        return Root.Everyone().Any(e => e.Attributes.ContainsKey("onback") && Visible(e));
    }

    public bool Back()
    {
        if (popup.Field is not null)
        {
            popup.Close();
            return true;
        }
        UiElement? target = null;
        for (var e = focus.Now; e is not null && target is null; e = e.Parent)
            if (e.Attributes.ContainsKey("onback")) target = e;
        target ??= Root.Everyone().LastOrDefault(e => e.Attributes.ContainsKey("onback") && Visible(e));
        if (target is null) return false;
        BackPressed?.Invoke(target);
        return true;
    }

    /// <summary>Действия, которыми листается видимый ряд вкладок (атрибуты tab-previous, tab-next); "" — свои кнопки по умолчанию.</summary>
    public (string Previous, string Next) TabActions() =>
        Root.Everyone().FirstOrDefault(e => e.Attributes.ContainsKey("tabs") && Visible(e)) is { } bar ? (bar.Get("tab-previous"), bar.Get("tab-next")) : ("", "");

    /// <summary>
    /// Соседняя вкладка (бамперы LB/RB, L1/R1; на клавиатуре Q/E): в первом видимом элементе с атрибутом tabs щёлкнуть
    /// следующую или прошлую кнопку (свой порядок — атрибут tab-list, id объектов холста). Какая сейчас — с классом
    /// selected (или та, в которой выбор). dir: +1 — вправо, −1 — влево.
    /// </summary>
    public bool SwitchTab(int dir)
    {
        if (Root.Everyone().FirstOrDefault(e => e.Attributes.ContainsKey("tabs") && Visible(e)) is not { } bar)
            return false;
        // свой список (tab-list: id объектов холста по порядку) — когда вкладки лежат вперемешку с другими кнопками панели
        var listed = bar.Get("tab-list").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var candidates = listed.Length > 0
            ? listed.Select(id => bar.Everyone().FirstOrDefault(e => e.Get("data-entity") == id)).OfType<UiElement>()
            : bar.Everyone().Where(e => e != bar);
        var tabs = candidates.Where(e => UiControls.CanFocus(e) && Visible(e)).ToList();
        if (tabs.Count == 0) return false;
        int now = tabs.FindIndex(t => t.HasClass("selected") || (focus.Now is { } f && Holds(t, f)));
        var next = tabs[((now < 0 ? 0 : now + dir) % tabs.Count + tabs.Count) % tabs.Count];
        foreach (var tab in tabs) tab.SetClass("selected", tab == next);   // какая теперь текущая — для следующего нажатия и для стилей
        Click(next);
        return true;
    }

    private static bool Holds(UiElement outer, UiElement inner)
    {
        for (UiElement? e = inner; e is not null; e = e.Parent)
            if (e == outer) return true;
        return false;
    }
}
