using System.Text.Json;
using PG.Components;
using PG.Core;
using PG.Pages;

namespace PG.EditorHost;

/// <summary>
/// События страницы, настроенные на компоненте UiDocument (поле Events): у какого элемента — что случилось — что вызвать.
/// То же, что OnClick у кнопки холста, только кнопка — элемент страницы, и находят его по id.
/// </summary>
public sealed class PageListeners
{
    private sealed record Listener(string Element, PageEventKind On, GameEvent Call);

    private readonly List<Listener> all = [];

    /// <summary>Прочитать поле Events: [{Element, On, Call}]. Испорченное и пустое пропускается.</summary>
    public static PageListeners Read(JsonElement events)
    {
        var found = new PageListeners();
        if (events.ValueKind != JsonValueKind.Array) return found;
        foreach (var one in events.EnumerateArray())
        {
            var row = new ComponentReader(one);
            string element = row.Text("Element", "");
            var call = GameEvent.Read(row.Json("Call"));
            if (element.Length == 0 || call.Count == 0) continue;
            if (!Enum.TryParse(row.Text("On", nameof(PageEventKind.Click)), out PageEventKind on)) continue;
            found.all.Add(new Listener(element, on, call));
        }
        return found;
    }

    /// <summary>Сколько событий настроено.</summary>
    public int Count => all.Count;

    /// <summary>
    /// «Назад» страница отдаёт только элементу с атрибутом onback. Чтобы событие Back из «Свойств» работало без правки HTML,
    /// ставим этот атрибут сами: элементу с нужным id, а для «всей страницы» — корню.
    /// </summary>
    public void MarkBack(UiElement root)
    {
        foreach (var listener in all.Where(l => l.On == PageEventKind.Back))
        {
            var target = listener.Element == PageEvent.WholePage ? root : root.Everyone().FirstOrDefault(e => e.Id == listener.Element);
            if (target is not null && !target.Attributes.ContainsKey("onback")) target.Set("onback", "");
        }
    }

    /// <summary>С элементом что-то сделали: вызвать всё, что на это настроено. value — новое значение (у Change).</summary>
    public void Fire(UiElement element, PageEventKind on, JsonElement? value = null)
    {
        foreach (var listener in all)
        {
            if (listener.On != on || !Concerns(listener.Element, element)) continue;
            if (value is { } given) listener.Call.Invoke(given);
            else listener.Call.Invoke();
        }
    }

    /// <summary>Событие элемента касается и тех, внутри кого он стоит: щелчок по надписи в кнопке — щелчок по кнопке.</summary>
    private static bool Concerns(string wanted, UiElement element)
    {
        if (wanted == PageEvent.WholePage) return true;
        for (UiElement? e = element; e is not null; e = e.Parent)
            if (e.Id == wanted) return true;
        return false;
    }
}
