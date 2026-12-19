using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>
/// Вкладки слоёв графа (несколько графов в одном файле, как слои «Аниматора») и «＋» — новый слой.
/// Щелчок по вкладке открывает слой и показывает его поля в «Свойствах». У графа без слоёв вкладок не видно.
/// </summary>
public sealed class GraphLayerTabs : VisualElement
{
    public GraphLayerTabs() => AddToClassList("gr-layers");

    /// <summary>Щёлкнули по вкладке слоя: открыть его (id слоя).</summary>
    public event Action<string>? Opened;

    /// <summary>Нажали «＋»: новый слой.</summary>
    public event Action? Added;

    public void Show(IReadOnlyList<(string Id, string Name)> layers, string open)
    {
        Clear();
        style.display = layers.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        foreach (var (id, name) in layers)
        {
            var tab = new Button(() => Opened?.Invoke(id)) { text = name };
            tab.AddToClassList("gr-layer");
            if (id == open) tab.AddToClassList("gr-layer-open");
            Add(tab);
        }
        if (layers.Count == 0) return;
        var add = new Button(() => Added?.Invoke()) { text = "＋" };
        add.AddToClassList("gr-layer-add");
        Add(add);
    }
}
