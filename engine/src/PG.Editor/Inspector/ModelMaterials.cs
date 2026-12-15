using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Материалы модели на её странице в «Свойствах». Сверху — общий материал для всех объектов с этой моделью
/// (её 12.12: «встроить материал, чтобы был единый материал в слотах у разных моделей»): строка на каждый материал
/// модели, в ней — файл .pgmat. Свой слот у объекта (Mesh Renderer → Materials) всё равно главнее.
/// Под ними — «Достать материалы»: материалы из файла модели становятся отдельными .pgmat.
/// </summary>
public sealed class ModelMaterials : VisualElement
{
    private readonly string model;
    private readonly Dictionary<string, AssetField> slots = [];

    public ModelMaterials(string id)
    {
        model = id;
        EditorWords.Load(["model.remap", "model.remap_tip", "model.extract", "model.extract_tip"]);
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-model-materials");
        var title = new Label(EditorWords.Of("model.remap")) { tooltip = EditorWords.Of("model.remap_tip") };
        title.AddToClassList("pg-group");
        Add(title);
        foreach (var (key, name, _) in Asked())
        {
            var field = new AssetField(name, "pgmat");
            field.RegisterValueChangedCallback(e => Call("model_remap", new() { ["id"] = model, ["slot"] = key, ["file"] = e.newValue }));
            slots[key] = field;
            Add(field);
        }
        var extract = new Button(() => Call("model_extract", new() { ["id"] = model }))
        {
            text = EditorWords.Of("model.extract"),
            tooltip = EditorWords.Of("model.extract_tip"),
        };
        extract.AddToClassList("pg-action");
        Add(extract);
        Load();
        Bindings.Watch(this, Load);                     // материал поменяли (или отменили) — строки показывают новое
    }

    /// <summary>Слоты модели: ключ («#0» или имя детали без материала), имя материала в модели, его файл .pgmat.</summary>
    private List<(string Key, string Name, string File)> Asked()
    {
        try
        {
            var answer = ExtensionHost.Current.Bridge.Call("model_materials", new() { ["id"] = model });
            return [.. answer.EnumerateArray().Select(s => (s[0].GetString() ?? "", s[1].GetString() ?? "", s[2].GetString() ?? ""))];
        }
        catch (EditorException)
        {
            return [];                                  // файл модели не прочитать: о нём скажет «что внутри» ниже
        }
    }

    private void Load()
    {
        foreach (var (key, _, file) in Asked())
            if (slots.TryGetValue(key, out var field)) field.SetValueWithoutNotify(file);
    }

    private static void Call(string command, Dictionary<string, object?> with)
    {
        try
        {
            ExtensionHost.Current.Bridge.Call(command, with);
        }
        catch (EditorException)
        {
        }
    }
}
