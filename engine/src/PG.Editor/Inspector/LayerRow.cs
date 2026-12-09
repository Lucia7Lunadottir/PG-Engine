using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Слой и теги объекта под его именем, как в шапке «Свойств» Unity. «Изменить список…» открывает настройки слоёв проекта.</summary>
public sealed class LayerRow : VisualElement
{
    private const string Edit = "\u0001edit";        // последняя строка списка — не слой, а «изменить список»

    public LayerRow(SceneObject target)
    {
        EditorWords.Load(["layers.layer", "layers.tags", "layers.edit"]);
        string shown = "";
        AddToClassList("pg-layer-row");
        style.flexDirection = FlexDirection.Column;
        var row = new Row();
        row.AddToClassList("pg-pair");
        var layer = new DropdownField(EditorWords.Of("layers.layer"), [], -1) { formatListItemCallback = v => v == Edit ? EditorWords.Of("layers.edit") : v };
        layer.style.flexGrow = 1;
        var tags = new Button { text = "—" };
        tags.AddToClassList("pg-tags");
        var tagsLabel = new Label(EditorWords.Of("layers.tags"));
        tagsLabel.AddToClassList("pg-tags-label");
        row.Add(layer);
        row.Add(tagsLabel);
        row.Add(tags);
        Add(row);
        var list = new VisualElement();
        list.AddToClassList("pg-tag-list");
        list.style.display = DisplayStyle.None;
        Add(list);
        tags.clicked += () =>
        {
            list.style.display = list.style.display.value == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None;
            Load();
        };
        layer.RegisterValueChangedCallback(e =>
        {
            if (e.newValue == Edit)
            {
                layer.SetValueWithoutNotify(e.previousValue);
                ExtensionHost.Current.Bridge.Call("edit_layers");
            }
            else target.Layer = e.newValue;
        });
        void Load()
        {
            List<string> layers, known;
            IReadOnlyList<string> mine;
            string now;
            try
            {
                var data = ExtensionHost.Current.Bridge.Call("layers_and_tags");
                layers = [.. data.GetProperty("layers").EnumerateArray().Select(v => v.GetString()!)];
                known = [.. data.GetProperty("tags").EnumerateArray().Select(v => v.GetString()!)];
                mine = target.Tags;
                now = target.Layer;
            }
            catch (EditorException)
            {
                return;                                 // объект удалили
            }
            if (!layers.Contains(now)) layers.Add(now);
            layer.choices = [.. layers, Edit];
            layer.SetValueWithoutNotify(now);
            tags.text = mine.Count > 0 ? string.Join(", ", mine) : "—";
            var state = string.Join("|", known) + "#" + string.Join("|", mine) + list.style.display.value;
            if (state == shown) return;
            shown = state;
            list.Clear();
            foreach (var tag in known.Concat(mine).Distinct())
            {
                var on = new Toggle(tag) { value = mine.Contains(tag) };
                on.RegisterValueChangedCallback(e => target.Tags = [.. target.Tags.Where(t => t != tag), .. e.newValue ? new[] { tag } : []]);
                list.Add(on);
            }
            list.Add(new Button(() => ExtensionHost.Current.Bridge.Call("edit_layers")) { text = EditorWords.Of("layers.edit") });
        }
        Load();
        Bindings.Watch(this, Load);
    }
}
