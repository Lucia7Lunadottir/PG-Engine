using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Строка префаба под именем: чей это экземпляр, «Применить ко всем копиям» и «Вернуть как в префабе», как у старых «Свойств».</summary>
public sealed class PrefabBar : VisualElement
{
    public PrefabBar(SceneObject target)
    {
        EditorWords.Load(["prefab.apply", "prefab.revert", "prefab.modified"]);
        AddToClassList("pg-prefab");
        style.flexDirection = FlexDirection.Column;
        var title = new Label();
        title.AddToClassList("pg-group");
        Add(title);
        var buttons = new Row();
        buttons.AddToClassList("pg-pair");
        var apply = new Button(() => Act(target, "apply")) { text = EditorWords.Of("prefab.apply") };
        var revert = new Button(() => Act(target, "revert")) { text = EditorWords.Of("prefab.revert") };
        buttons.Add(apply);
        buttons.Add(revert);
        Add(buttons);
        void Load()
        {
            JsonElement state;
            try
            {
                state = ExtensionHost.Current.Bridge.Call("prefab_state", new() { ["id"] = target.Id });
            }
            catch (EditorException)
            {
                return;
            }
            bool copy = state.ValueKind == JsonValueKind.Object;
            style.display = copy ? DisplayStyle.Flex : DisplayStyle.None;
            if (!copy) return;
            bool changed = state.GetProperty("modified").GetBoolean();
            title.text = $"◆ {state.GetProperty("name").GetString()}" + (changed ? $"  ({EditorWords.Of("prefab.modified")})" : "");
            apply.SetEnabled(changed);
            revert.SetEnabled(changed);
        }
        Load();
        Bindings.Watch(this, Load);
    }

    private static void Act(SceneObject target, string what)
    {
        try
        {
            ExtensionHost.Current.Bridge.Call("prefab_action", new() { ["id"] = target.Id, ["what"] = what });
        }
        catch (EditorException e)
        {
            EditorDialog.Message(e.Message);            // нельзя применить — сказать почему, как старые «Свойства»
        }
    }
}

/// <summary>Числа, которые VFX Graph отдаёт объекту (узлы с именем): раздел «Values» в карточке VisualEffect. Другой граф — другие поля.</summary>
public sealed class GraphValues : VisualElement
{
    private readonly SceneObject target;
    private string shown = "";

    public GraphValues(SceneObject target)
    {
        this.target = target;
        style.flexDirection = FlexDirection.Column;
        Load();
        Bindings.Watch(this, Load);
    }

    private void Load()
    {
        JsonElement fields;
        try
        {
            fields = ExtensionHost.Current.Bridge.Call("graph_values", new() { ["id"] = target.Id });
        }
        catch (EditorException)
        {
            return;
        }
        if (fields.GetRawText() == shown) return;
        shown = fields.GetRawText();
        Clear();
        if (fields.GetArrayLength() == 0) return;
        var section = new Foldout { text = "Values" };
        section.AddToClassList("pg-section");
        foreach (var f in fields.EnumerateArray().Select(Schema.Parse))
            if (f.Kind is not ("hidden" or "header")) section.Add(FieldMakers.For(f.Kind).Make(f, Slot(f)));
        Add(section);
    }

    /// <summary>Значение внутри VisualEffect.Values: читается оттуда, пишется словарём целиком.</summary>
    private FieldSlot Slot(SchemaField f)
    {
        JsonElement Values()
        {
            var all = target.Get("VisualEffect", "Values");
            return all.ValueKind == JsonValueKind.Object ? all : default;
        }
        Dictionary<string, object?> With(object? value)
        {
            var all = Values();
            var result = all.ValueKind == JsonValueKind.Object ? all.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()) : [];
            result[f.Name] = Bridge.Plain(value);
            return result;
        }
        return new(target, "VisualEffect", "Values",
            () => Values() is { ValueKind: JsonValueKind.Object } all && all.TryGetProperty(f.Name, out var v) ? v : f.Default,
            value => target.Set("VisualEffect", "Values", With(value)))
        {
            Continue = value => target.Set("VisualEffect", "Values", With(value), EditMerge.Key($"{target.Id}/VisualEffect/Values/{f.Name}")),
        };
    }
}

/// <summary>Что внутри модели: сетки, материалы (щелчок — открыть материал), анимации, мимика, кости. Как раскрытая модель в Unity.</summary>
public sealed class ModelContents : VisualElement
{
    public ModelContents(string id)
    {
        EditorWords.Load(["model.meshes", "model.materials", "model.clips", "model.shapes", "model.bones"]);
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-model");
        JsonElement inside;
        try
        {
            inside = ExtensionHost.Current.Bridge.Call("model_contents", new() { ["id"] = id });
        }
        catch (EditorException e)
        {
            Add(new HelpBox(e.Message, HelpBoxMessageType.Warning));
            return;
        }
        Group("model.meshes", inside.GetProperty("meshes").EnumerateArray().Select(m => (m[0].GetString()!, m[1].GetInt32().ToString("N0").Replace(',', ' '), "")));
        Group("model.materials", inside.GetProperty("materials").EnumerateArray().Select(m => (m[0].GetString()!, Path.GetFileName(m[1].GetString()!), m[1].GetString()!)));
        Group("model.clips", inside.GetProperty("clips").EnumerateArray().Select(c => (c.GetString()!, "", "")));
        Group("model.shapes", inside.GetProperty("shapes").EnumerateArray().Select(s => (s.GetString()!, "", "")));
        if (inside.GetProperty("bones").GetInt32() is > 0 and var bones) Add(new Label($"{EditorWords.Of("model.bones")}: {bones}"));
    }

    private void Group(string key, IEnumerable<(string Name, string About, string File)> items)
    {
        var list = items.ToList();
        if (list.Count == 0) return;
        var group = new Foldout { text = $"{EditorWords.Of(key)} · {list.Count}", value = list.Count <= 8 };
        group.AddToClassList("pg-section");
        foreach (var (name, about, file) in list)
        {
            var row = new Row();
            row.AddToClassList("pg-pair");
            var title = new Label(name);
            title.style.flexGrow = 1;
            row.Add(title);
            if (file.Length > 0) row.Add(new Button(() => ExtensionHost.Current.Bridge.Call("open_asset", new() { ["path"] = file })) { text = about });
            else if (about.Length > 0) row.Add(new Label(about));
            group.Add(row);
        }
        Add(group);
    }
}
