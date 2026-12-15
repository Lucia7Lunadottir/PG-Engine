namespace PG.UIElements;

/// <summary>Событие элемента, как в UI Toolkit. target — тот, с кем случилось.</summary>
public abstract class EventBase
{
    public VisualElement? target { get; internal set; }
}

/// <summary>Нажали и отпустили. Всплывает к родителям.</summary>
public sealed class ClickEvent : EventBase;

/// <summary>Мышь зашла на элемент.</summary>
public sealed class PointerEnterEvent : EventBase;

/// <summary>Мышь ушла с элемента.</summary>
public sealed class PointerLeaveEvent : EventBase;

/// <summary>Мышь над элементом или тянет его: position — на странице, localPosition — от левого верхнего угла элемента.</summary>
public abstract class PointerEventBase : EventBase
{
    public System.Numerics.Vector2 position { get; internal set; }
    public System.Numerics.Vector2 localPosition { get; internal set; }
    /// <summary>0 — левая кнопка, 1 — правая, 2 — средняя (как в Unity).</summary>
    public int button { get; internal set; }

    /// <summary>Зажат ли Ctrl, Shift, Alt в момент события.</summary>
    public bool ctrlKey { get; internal set; }
    public bool shiftKey { get; internal set; }
    public bool altKey { get; internal set; }
}

/// <summary>
/// Правая кнопка мыши на элементе — время показать меню:
/// <c>clip.RegisterCallback&lt;ContextClickEvent&gt;(e => ShowMenu(e.position));</c> Всплывает к родителям.
/// </summary>
public sealed class ContextClickEvent : PointerEventBase;

/// <summary>
/// Колесо мыши над элементом: delta — щелчки (вверх — больше нуля). Элемент, который слушает колесо, забирает его:
/// страница под ним не прокручивается. <c>lane.RegisterCallback&lt;WheelEvent&gt;(e => Zoom(e.delta, e.ctrlKey));</c>
/// </summary>
public sealed class WheelEvent : PointerEventBase
{
    public float delta { get; internal set; }
}

/// <summary>
/// Раскладка дала элементу другой размер (в том числе первый): время перерисовать то, что зависит от ширины и высоты.
/// <c>lane.RegisterCallback&lt;GeometryChangedEvent&gt;(_ => Redraw());</c> К родителям не всплывает.
/// </summary>
public sealed class GeometryChangedEvent : EventBase;

/// <summary>
/// Из поля ввода ушли: печатать закончили. cancelled — нажали Escape (правку не принимать); иначе Enter или щелчок мимо.
/// <c>name.RegisterCallback&lt;FocusOutEvent&gt;(e => { if (!e.cancelled) Rename(name.value); });</c>
/// </summary>
public sealed class FocusOutEvent : EventBase
{
    public bool cancelled { get; internal set; }

    /// <summary>Нажали Enter (а не щёлкнули в другое место): в поиске — «взять первое найденное».</summary>
    public bool submitted { get; internal set; }
}

/// <summary>
/// Клавиша, пока мышь над элементом и в поле ввода не печатают: key — имя («Delete», «Left», «Enter») или буква («s»).
/// Получает ближайший из элемента под мышью и его родителей, кто слушает клавиши.
/// </summary>
public sealed class KeyDownEvent : EventBase
{
    public string key { get; internal set; } = "";
    public bool ctrlKey { get; internal set; }
    public bool shiftKey { get; internal set; }
    public bool altKey { get; internal set; }
}

/// <summary>Нажали кнопку мыши. До отпускания элемент получает и PointerMoveEvent, даже за своим краем.</summary>
public sealed class PointerDownEvent : PointerEventBase;

/// <summary>Мышь сдвинулась: над элементом или пока его тянут.</summary>
public sealed class PointerMoveEvent : PointerEventBase
{
    /// <summary>Кнопка зажата: тянут.</summary>
    public bool pressed { get; internal set; }
}

/// <summary>Отпустили кнопку мыши.</summary>
public sealed class PointerUpEvent : PointerEventBase;

/// <summary>Поле поменяло значение: <c>slider.RegisterValueChangedCallback(e => Volume(e.newValue))</c>.</summary>
public sealed class ChangeEvent<T> : EventBase
{
    public T previousValue { get; internal set; } = default!;
    public T newValue { get; internal set; } = default!;
}

/// <summary>Поле умеет показать «—»: у выделенных объектов значения разные</summary>
public interface IMixedValue
{
    bool showMixedValue { get; set; }
}

public delegate void EventCallback<in TEvent>(TEvent evt);

/// <summary>Поле со значением: Toggle, Slider, TextField, DropdownField.</summary>
public interface INotifyValueChanged<T>
{
    T value { get; set; }

    /// <summary>Поставить значение, не вызывая ChangeEvent.</summary>
    void SetValueWithoutNotify(T newValue);
}

public static class NotifyValueChangedExtensions
{
    public static bool RegisterValueChangedCallback<T>(this INotifyValueChanged<T> field, EventCallback<ChangeEvent<T>> callback)
    {
        if (field is not VisualElement element) return false;
        element.RegisterCallback(callback);
        return true;
    }

    public static bool UnregisterValueChangedCallback<T>(this INotifyValueChanged<T> field, EventCallback<ChangeEvent<T>> callback)
    {
        if (field is not VisualElement element) return false;
        element.UnregisterCallback(callback);
        return true;
    }
}
