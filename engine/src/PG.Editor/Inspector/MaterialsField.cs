using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Материалы модели, как список Materials у MeshRenderer: строка на каждый слот модели.
/// Значение — {слот: файл .pgmat} только для заменённых: выбрали материал самой модели или «из модели» — слот снова следует за моделью.
/// </summary>
public sealed class MaterialsField : VisualElement
{
    private static string FromModel => EditorWords.Of("materials.from_model");
    private readonly FieldSlot slot;
    private readonly Dictionary<string, (DropdownField Field, string Base)> slots = [];
    private readonly Dictionary<string, string> titles = [];       // ключ слота → имя материала в модели

    public MaterialsField(FieldSlot slot)
    {
        this.slot = slot;
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-event");
        Add(new Label("Materials"));
        IReadOnlyList<(string Key, string Base, string Title)> found;
        try
        {
            found = slot.Owner.MaterialSlots(slot.Component, slot.Field, slot.Row);
        }
        catch (EditorException)
        {
            found = [];
        }
        if (found.Count == 0) style.display = DisplayStyle.None;     // готовая форма (куб, шар): у неё одно поле Material выше
        List<string> files;
        try
        {
            files = [.. Project.Files("pgmat").Order()];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            files = [];
        }
        foreach (var (name, baseFile, title) in found)
        {
            var choices = files.Contains(baseFile) || baseFile.Length == 0 ? files : [baseFile, .. files];
            var field = new DropdownField(title, ["", .. choices], 0)
            {
                formatListItemCallback = v => v.Length == 0 ? FromModel : v == baseFile ? $"{v}  ({FromModel.ToLowerInvariant()})" : v,
            };
            field.RegisterValueChangedCallback(e => Write(name, e.newValue));
            slots[name] = (field, baseFile);
            titles[name] = title;
            var row = new Row();
            field.style.flexGrow = 1;
            row.Add(field);
            MaterialBall materialBall = new MaterialBall(() => Read().GetValueOrDefault(name, Legacy(Read(), name, baseFile)));
            materialBall.style.width = 25;
            materialBall.style.height = 25;
            row.Add(materialBall);      // что сейчас в слоте: своё или модели
            Add(row);
        }
        Load();
        Bindings.Watch(this, Load);
    }

    private Dictionary<string, string> Read()
    {
        var value = slot.Read();
        return value.ValueKind != JsonValueKind.Object ? [] :
            value.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }

    private void Load()
    {
        var now = Read();
        foreach (var (name, (field, baseFile)) in slots)
            field.SetValueWithoutNotify(now.GetValueOrDefault(name, Legacy(now, name, baseFile)));
    }

    /// <summary>Запись до 14.12 — по имени материала (подписи слота), а не по ключу «#номер».</summary>
    private string Legacy(Dictionary<string, string> now, string key, string baseFile) =>
        titles.TryGetValue(key, out var title) && now.TryGetValue(title, out var file) ? file : baseFile;

    private void Write(string name, string file)
    {
        var all = Read();
        foreach (var (key, title) in titles)            // старые записи по имени — на ключи: слоты с одинаковым именем больше не сливаются
            if (!all.ContainsKey(key) && all.TryGetValue(title, out var old) && key != title)
                all[key] = old;
        foreach (var (key, title) in titles)
            if (key != title)
                all.Remove(title);
        all.Remove(name);
        if (file.Length > 0 && file != slots[name].Base) all[name] = file;
        slot.Write(all);
    }
}

internal sealed class MaterialsMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["materials"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => new MaterialsField(slot);
}
