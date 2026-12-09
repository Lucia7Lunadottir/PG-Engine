using PG.UIElements;

namespace PG;

/// <summary>
/// Интерфейс объекта, как UIDocument в Unity. rootVisualElement — корень страницы (компонент UiDocument: HTML, UXML или пустая)
/// или холста (Canvas). Собирай в C# или ищи готовое: <c>root.Q&lt;Button&gt;("play").clicked += Play</c>.
/// </summary>
public readonly struct UIDocument(ObjectLink owner)
{
    /// <summary>null — у объекта нет ни страницы, ни холста, или игра ещё не показала их.</summary>
    public VisualElement? rootVisualElement => World.Current?.Pages?.RootOf(owner.Id) is { } root ? VisualElement.Of(root) : null;
}
