using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// «Детали» строки уровня LOD на странице модели: галочка на каждую деталь модели (узел с сеткой), как Renderers у LOD Group в
/// Unity (её 17.12: «не могу использовать свои LOD, никак не настроить Billboard»). Значение — имена через «|»; ничего не
/// отмечено — по именам (_LODn). Список деталей даёт редактор (команда model_nodes) для модели, которую показывают «Свойства».
/// </summary>
public sealed class PartsField : VisualElement
{
    private readonly FieldSlot slot;
    private readonly List<(string Name, Toggle Check)> checks = [];

    public PartsField(string label, FieldSlot slot)
    {
        this.slot = slot;
        EditorWords.Load(["lod.parts_by_names"]);
        style.flexDirection = FlexDirection.Column;
        Add(new Label(label));
        string[] nodes;
        try
        {
            nodes = [.. ExtensionHost.Current.Bridge.Call("model_nodes").EnumerateArray().Select(e => e.GetString() ?? "")];
        }
        catch (EditorException e)
        {
            Add(new HelpBox(e.Message, HelpBoxMessageType.Warning));
            return;
        }
        foreach (var node in nodes)
        {
            var check = new Toggle(node);
            check.style.marginLeft = 12;
            check.RegisterValueChangedCallback(_ => Save());
            checks.Add((node, check));
            Add(check);
        }
        Add(hint);
        hint.AddToClassList("pg-hint");
        Load();
        Bindings.Watch(this, Load);
    }

    private readonly Label hint = new();

    private string[] Chosen() => slot.Read() is { ValueKind: JsonValueKind.String } v
        ? v.GetString()!.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];

    private void Load()
    {
        var chosen = Chosen();
        foreach (var (name, check) in checks) check.SetValueWithoutNotify(chosen.Contains(name));
        hint.text = chosen.Length == 0 ? EditorWords.Of("lod.parts_by_names") : "";
    }

    private void Save()
    {
        slot.Write(string.Join("|", checks.Where(c => c.Check.value).Select(c => c.Name)));
        hint.text = checks.Any(c => c.Check.value) ? "" : EditorWords.Of("lod.parts_by_names");
    }
}

internal sealed class PartsMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["parts"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => new PartsField(Schema.Label(f.Name), slot);
}
