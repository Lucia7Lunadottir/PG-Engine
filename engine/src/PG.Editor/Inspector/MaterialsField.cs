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

    public MaterialsField(FieldSlot slot)
    {
        this.slot = slot;
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-event");
        Add(new Label("Materials"));
        IReadOnlyList<(string Value, string Title)> found;
        try
        {
            found = slot.Owner.Choices(slot.Component, slot.Field);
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
        foreach (var (name, baseFile) in found)
        {
            var choices = files.Contains(baseFile) || baseFile.Length == 0 ? files : [baseFile, .. files];
            var field = new DropdownField(name, ["", .. choices], 0)
            {
                formatListItemCallback = v => v.Length == 0 ? FromModel : v == baseFile ? $"{v}  ({FromModel.ToLowerInvariant()})" : v,
            };
            field.RegisterValueChangedCallback(e => Write(name, e.newValue));
            slots[name] = (field, baseFile);
            var row = new Row();
            field.style.flexGrow = 1;
            row.Add(field);
            row.Add(new MaterialBall(() => Read().GetValueOrDefault(name, baseFile)));      // что сейчас в слоте: своё или модели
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
            field.SetValueWithoutNotify(now.GetValueOrDefault(name, baseFile));
    }

    private void Write(string name, string file)
    {
        var all = Read();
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
