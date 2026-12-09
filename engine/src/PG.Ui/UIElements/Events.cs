namespace PG.UIElements;

/// <summary>Событие элемента, как в UI Toolkit. target — тот, с кем случилось.</summary>
public abstract class EventBase
{
    public VisualElement? target { get; internal set; }
}

/// <summary>Нажали и отпустили. Всплывает к родителям, как в Unity.</summary>
public sealed class ClickEvent : EventBase;

/// <summary>Мышь зашла на элемент.</summary>
public sealed class PointerEnterEvent : EventBase;

/// <summary>Мышь ушла с элемента.</summary>
public sealed class PointerLeaveEvent : EventBase;

/// <summary>Поле поменяло значение: <c>slider.RegisterValueChangedCallback(e => Volume(e.newValue))</c>.</summary>
public sealed class ChangeEvent<T> : EventBase
{
    public T previousValue { get; internal set; } = default!;
    public T newValue { get; internal set; } = default!;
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
