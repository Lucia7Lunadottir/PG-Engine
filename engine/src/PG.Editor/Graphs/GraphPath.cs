using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Путь до открытой группы узлов после имени файла: «⌂ › Бой › Атака». «⌂» — кнопка на верх, шаги — кнопки на свой
/// уровень, открытая группа — просто надпись. На верхнем уровне пути не видно.
/// </summary>
public sealed class GraphPath : VisualElement
{
    public GraphPath() => AddToClassList("gr-path");

    /// <summary>Нажали шаг пути: открыть эту группу (пусто — верх).</summary>
    public event Action<string>? Entered;

    public void Show(IReadOnlyList<(string Id, string Title)> steps)
    {
        Clear();
        style.display = steps.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        if (steps.Count == 0) return;
        Add(Step("", "⌂"));
        for (int step = 0; step < steps.Count; step++)
        {
            var (id, title) = steps[step];
            Add(new Label("›"));
            bool open = step == steps.Count - 1;
            Add(open ? new Label(title) : Step(id, title));
        }
    }

    private Button Step(string group, string text) => new(() => Entered?.Invoke(group)) { text = text };
}
