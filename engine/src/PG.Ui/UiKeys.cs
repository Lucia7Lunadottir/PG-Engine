namespace PG.Pages;

/// <summary>
/// Какие клавиши-модификаторы зажаты в момент события мыши, колеса или клавиши; Middle — мышь нажата средней кнопкой. Их сообщает тот, кто принимает ввод
/// (игра, окно редактора), перед тем как отдать событие странице: <see cref="UiDocument.Modifiers"/>.
/// </summary>
public readonly record struct UiKeys(bool Ctrl, bool Shift, bool Alt, bool Middle = false)
{
    /// <summary>Что зажато сейчас: читают обработчики событий (PG.UIElements: ctrlKey, shiftKey, altKey).</summary>
    [field: ThreadStatic]
    public static UiKeys Now { get; internal set; }
}
