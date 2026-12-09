using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Своя карточка компонента, как CustomEditor в Unity: рисует часть полей по-своему (якоря RectTransform),
/// остальные поля — обычные. Новая карточка = новый класс в <see cref="CustomCards.All"/>.
/// </summary>
public interface ICustomCard
{
    string Component { get; }

    /// <summary>Поля, которые карточка показывает сама: обычными их не строить.</summary>
    IReadOnlySet<string> Replaces { get; }

    /// <summary>Своя часть карточки — над обычными полями.</summary>
    VisualElement Top(SceneObject target);
}

public static class CustomCards
{
    public static readonly ICustomCard[] All = [new RectCard()];

    public static ICustomCard? For(string component) => All.FirstOrDefault(c => c.Component == component);
}
