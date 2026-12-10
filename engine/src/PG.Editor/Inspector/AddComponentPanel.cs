using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>«Добавить компонент» с поиском и группами. Уже добавленные не показываются.</summary>
public sealed class AddComponentPanel : VisualElement
{
    private readonly IReadOnlyList<SceneObject> targets;
    private readonly TextField search = new() { placeholder = EditorWords.Of("hierarchy.search") };
    private readonly VisualElement list = new();
    private readonly VisualElement drawer = new();

    public AddComponentPanel(SceneObject target) : this([target]) { }

    /// <summary>Несколько выделенных: в списке то, чего нет хотя бы у одного; добавляется тем, у кого нет.</summary>
    public AddComponentPanel(IReadOnlyList<SceneObject> targets)
    {
        this.targets = targets;
        AddToClassList("pg-add");
        style.flexDirection = FlexDirection.Column;
        var open = new Button(Flip) { text = EditorWords.Of("inspector.add_component") };
        open.AddToClassList("pg-add-button");
        Add(open);
        drawer.style.display = DisplayStyle.None;
        drawer.style.flexDirection = FlexDirection.Column;
        list.AddToClassList("pg-add-list");                     // своя прокрутка, как всплывающее окошко
        search.RegisterValueChangedCallback(_ => Fill());
        drawer.Add(search);
        drawer.Add(list);
        Add(drawer);
    }

    private void Flip()
    {
        bool show = drawer.style.display.value == DisplayStyle.None;
        drawer.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (show)
        {
            Fill();
            ScrollIntoView();           // внизу «Свойств» список открылся бы за краем окна
        }
    }

    /// <summary>Подходящие по поиску, по группам; щелчок — добавить.</summary>
    private void Fill()
    {
        list.Clear();
        var owned = targets.Select(t => t.Components.ToHashSet()).Aggregate((a, b) => { a.IntersectWith(b); return a; });
        var words = search.value.Trim();
        var wanted = Schema.Components.Keys.Where(n => !owned.Contains(n) && n != "Transform")
            .Where(n => words.Length == 0 || n.Contains(words, StringComparison.OrdinalIgnoreCase) || Schema.Label(n).Contains(words, StringComparison.OrdinalIgnoreCase));
        foreach (var group in wanted.GroupBy(n => Schema.GroupOf(n)).OrderBy(g => g.Key.Key))
        {
            var title = new Label(group.Key.Title);
            title.AddToClassList("pg-group");
            list.Add(title);
            foreach (var name in group.OrderBy(n => n))
            {
                var pick = new Button(() => { foreach (var t in targets.Where(t => !t.Components.Contains(name))) t.AddComponent(name); }) { text = Schema.Label(name) };
                pick.AddToClassList("pg-pick");
                list.Add(pick);
            }
        }
    }
}
