using PG.UIElements;
using PG.Editor.Inspector;

namespace PG.Editor.Hierarchy;

/// <summary>
/// Шапка «Иерархии» в режиме префаба, как в Unity: «‹ Имя префаба». Стрелка — назад к сцене (команда prefab_close);
/// подсказка — что правки префаба сохраняет Ctrl+S. Открыта сцена — шапки нет.
/// </summary>
public sealed class PrefabHeader : VisualElement
{
    private readonly Label title = new();

    public PrefabHeader(Action back)
    {
        AddToClassList("hr-prefab-header");
        style.flexDirection = FlexDirection.Row;
        var arrow = new Button(back) { text = "‹", tooltip = EditorWords.Of("prefab.stage_back") };
        arrow.AddToClassList("hr-prefab-back");
        title.AddToClassList("hr-prefab-title");
        title.style.flexGrow = 1;
        Add(arrow);
        Add(title);
        style.display = DisplayStyle.None;
    }

    /// <summary>Кнопка «назад» (для тестов).</summary>
    public Button Back => (Button)this[0];

    /// <summary>Открыт префаб name (пусто — сцена).</summary>
    public void Show(string name)
    {
        title.text = name;
        title.tooltip = EditorWords.Of("prefab.stage_title", name);
        style.display = name.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
