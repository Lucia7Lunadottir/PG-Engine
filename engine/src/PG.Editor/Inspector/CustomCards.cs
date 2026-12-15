using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Своя карточка компонента, как CustomEditor: рисует часть полей по-своему (якоря RectTransform),
/// остальные поля — обычные. Новая карточка = новый класс в <see cref="CustomCards.All"/>.
/// </summary>
public interface ICustomCard
{
    string Component { get; }

    /// <summary>Поле карточка показывает сама: обычным его не строить.</summary>
    bool Replaces(string field);

    /// <summary>Своя часть карточки — над обычными полями.</summary>
    VisualElement Top(SceneObject target);
}

public static class CustomCards
{
    public static readonly ICustomCard[] All = [new RectCard(), new TerrainCard(), new TreesCard(), new RigCard()];

    public static ICustomCard? For(string component) => All.FirstOrDefault(c => c.Component == component);
}
