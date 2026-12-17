using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Запись другого раздела в «Свойствах»: материал, настройки модели, файл данных, группа микшера…
/// Группы полей даёт редактор (те же, что у старых «Свойств»), поля — те же, что у компонентов.
/// Несколько выделенных — правка всем сразу одной отменой.
/// </summary>
public sealed class SectionPage : VisualElement
{
    private readonly string section;
    private readonly string[] ids;
    private JsonElement record;

    public SectionPage(JsonElement what)
    {
        section = what.GetProperty("section").GetString()!;
        ids = [.. what.GetProperty("ids").EnumerateArray().Select(i => i.GetString()!)];
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-section-page");
        if (ids.Length == 0)
        {
            Add(new HelpBox(EditorWords.Of("inspector.empty"), HelpBoxMessageType.Info));
            return;
        }
        var head = new Row();
        head.AddToClassList("pg-pair");
        var title = new Label(ids.Length > 1 ? EditorWords.Of("inspector.many", ids.Length) : ids[^1]);
        title.AddToClassList("pg-group");
        title.style.flexGrow = 1;
        head.Add(title);
        string view = what.TryGetProperty("view", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        head.Add(InspectorWindow.LockButton(what.TryGetProperty("locked", out var l) && l.ValueKind == JsonValueKind.True, view));
        Add(head);
        Bindings.Watch(this, Load);                     // первым: поля ниже читают уже свежую запись
        Load();
        var owner = new SceneObject("");                // ссылки на объекты сцены здесь не про объект: списки — общие
        foreach (var group in what.GetProperty("groups").EnumerateArray())
        {
            var path = group.GetProperty("path").EnumerateArray().Select(p => p.GetString()!).ToArray();
            var card = new Foldout { text = group.GetProperty("title").GetString() ?? "" };
            card.AddToClassList("pg-card");
            VisualElement into = card;
            var fields = group.GetProperty("fields").EnumerateArray().Select(Schema.Parse).ToList();
            var styles = fields.FirstOrDefault(f => f.Name == "Style");
            bool oneList = section == "materials" && styles is not null && fields.Any(f => f.Name == "Shader");     // шейдер — одним списком
            foreach (var f in fields)
            {
                if (f.Kind == "hidden") continue;
                if (oneList && f.Name == "Style") continue;                 // он — строка того же списка
                if (oneList && f.Name == "Shader")
                {
                    string Text(string name) => Slot(owner, [.. path, name], fields.First(x => x.Name == name)).Read() is { ValueKind: JsonValueKind.String } text ? text.GetString()! : "";
                    into.Add(new ShaderField(styles!.Options, Text, (name, value, merge) => Write([.. path, name], value, merge)));
                    continue;
                }
                if (f.Kind == "header")
                {
                    var part = new Foldout { text = Schema.Label(f.Name) };
                    part.AddToClassList("pg-section");
                    card.Add(part);
                    into = part;
                    continue;
                }
                into.Add(FieldMakers.Make(f, Slot(owner, [.. path, f.Name], f)));
                if (section == "models" && ids.Length == 1 && f.Name == "Cull") into.Add(new LodBar(ids[0]));     // полоса уровней — под полями LOD
            }
            Add(card);
        }
        if (section == "models" && ids.Length == 1)
        {
            Add(new ModelMaterials(ids[0]));
            Add(new ModelContents(ids[0]));
        }
        if (section == "textures" && ids.Length == 1) Add(new TexturePreview(ids[0]));
    }

    private void Load()
    {
        try
        {
            record = ExtensionHost.Current.Bridge.Call("section_get", new() { ["section"] = section, ["id"] = ids[^1] }).Clone();
        }
        catch (EditorException)
        {
            record = default;                           // запись убрали: поля покажут значения по умолчанию
        }
    }

    private FieldSlot Slot(SceneObject owner, string[] path, SchemaField f) => new(owner, section, f.Name,
        () =>
        {
            var at = record;
            foreach (var step in path)
                if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(step, out at))
                    return f.Default;
            return at;
        },
        value => Write(path, value, null))
    {
        Section = section,
        Path = path,
        Continue = value => Write(path, value, EditMerge.Key($"{section}/{string.Join(",", ids)}/{string.Join('/', path)}")),
    };

    private void Write(string[] path, object? value, string? merge)
    {
        var with = new Dictionary<string, object?> { ["section"] = section, ["ids"] = ids, ["path"] = path, ["value"] = Bridge.Plain(value ?? "") };
        if (merge is not null) with["merge"] = merge;
        ExtensionHost.Current.Bridge.Call("section_set", with);
    }
}

/// <summary>Скрипт из «Проекта»: имя, «Открыть код» и сам код.</summary>
public sealed class ScriptPage : VisualElement
{
    private const int MostLines = 400;

    public ScriptPage(string path)
    {
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-script-page");
        var title = new Label(Path.GetFileName(path));
        title.AddToClassList("pg-group");
        Add(title);
        Add(new Button(() => ExtensionHost.Current.Bridge.Call("open_script", new() { ["path"] = path })) { text = EditorWords.Of("inspector.code") });
        string code;
        try
        {
            var lines = File.ReadLines(path).Take(MostLines + 1).ToList();
            code = string.Join('\n', lines.Take(MostLines)) + (lines.Count > MostLines ? "\n…" : "");
        }
        catch (IOException e)
        {
            code = e.Message;
        }
        var text = new Label(code);
        text.AddToClassList("pg-code");
        Add(text);
    }
}
