using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Материалы объекта прямо в его «Свойствах»: под компонентами — карточка на каждый материал,
/// поправил поле — изменился сам файл материала (у всех, кто им пользуется). Поля те же, что у компонентов.
/// </summary>
public sealed class ObjectMaterials : VisualElement
{
    private readonly SceneObject target;
    private readonly Dictionary<string, JsonElement> records = [];
    private string shape = "";
    private readonly List<(VisualElement Element, SchemaField Field, string Key, string[] Path, IReadOnlyList<SchemaField> Group)> rows = [];

    public ObjectMaterials(SceneObject target)
    {
        this.target = target;
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-materials");
        Bindings.Watch(this, Load);                     // первым: поля ниже читают уже свежие записи
        Load();
        Bindings.Watch(this, Reveal);
        Reveal();
    }

    private static JsonElement Call(string name, Dictionary<string, object?> with) => ExtensionHost.Current.Bridge.Call(name, with);

    /// <summary>Материалы поменялись (другая модель, другой шейдер) — перестроить; иначе только перечитать значения.</summary>
    private void Load()
    {
        JsonElement found;
        try
        {
            found = Call("materials_of", new() { ["id"] = target.Id });
        }
        catch (EditorException)
        {
            return;                                     // объект удалили
        }
        records.Clear();
        foreach (var m in found.EnumerateArray())
        {
            var key = m.GetProperty("key").GetString()!;
            records[key] = Call("get_material", new() { ["key"] = key }).Clone();
        }
        var now = found.GetRawText();
        if (now == shape) return;
        shape = now;
        Clear();
        rows.Clear();
        foreach (var m in found.EnumerateArray()) Add(Card(m.Clone(), found.GetArrayLength() > 1));
    }

    private VisualElement Card(JsonElement material, bool several)
    {
        var key = material.GetProperty("key").GetString()!;
        var card = new Foldout { text = EditorWords.Of("materials.one", material.GetProperty("title").GetString()), value = !several };     // несколько — свёрнуты, как в старых
        card.AddToClassList("pg-card");
        card.AddToClassList("pg-material");
        card.tooltip = key;
        card.Add(new MaterialBall(() => key, large: true));     // шарик материала со всеми правками, как в старых «Свойствах»
        foreach (var group in material.GetProperty("groups").EnumerateArray())
        {
            var path = group.GetProperty("path").EnumerateArray().Select(p => p.GetString()!).ToArray();
            VisualElement into = card;
            if (group.GetProperty("title").GetString() is { } title && title != "Material")
            {
                var section = new Foldout { text = title };
                section.AddToClassList("pg-section");
                card.Add(section);
                into = section;
            }
            var fields = group.GetProperty("fields").EnumerateArray().Select(Schema.Parse).ToList();
            var styles = fields.FirstOrDefault(f => f.Name == "Style");
            bool oneList = styles is not null && fields.Any(f => f.Name == "Shader");     // шейдер — одним списком (ShaderField)
            foreach (var f in fields)
            {
                if (f.Kind is "hidden" or "header") continue;
                if (oneList && f.Name == "Style") continue;                 // он — строка того же списка
                VisualElement element = oneList && f.Name == "Shader"
                    ? new ShaderField(styles!.Options, name => Text(Slot(key, [.. path, name], fields.First(x => x.Name == name))),
                        (name, value, merge) => Write(key, [.. path, name], value, merge))
                    : FieldMakers.For(f.Kind).Make(f, Slot(key, [.. path, f.Name], f));
                rows.Add((element, f, key, path, fields));
                into.Add(element);
            }
        }
        return card;
    }

    /// <summary>
    /// Спрятать поля, которые сейчас не нужны (when / unless), как у компонентов: у стиля Lit нет «Look». В файле материала значения
    /// может не быть — тогда берётся обычное значение поля (её снимок 10.12: в новых «Свойствах» Look был виден).
    /// </summary>
    private void Reveal()
    {
        foreach (var (element, field, key, path, group) in rows)
        {
            JsonElement? Value(string name)
            {
                if (records.TryGetValue(key, out var at))
                {
                    foreach (var step in path.Append(name))
                        if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(step, out at)) { at = default; break; }
                    if (at.ValueKind != JsonValueKind.Undefined) return at;
                }
                return group.FirstOrDefault(f => f.Name == name)?.Default;
            }
            element.style.display = field.Visible(Value) ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    /// <summary>Ячейка «поле материала»: читается из записи материала, пишется в неё же; тянут ползунок — одна отмена.</summary>
    private FieldSlot Slot(string key, string[] path, SchemaField f) => new(target, "", f.Name,
        () =>
        {
            if (!records.TryGetValue(key, out var at)) return f.Default;
            foreach (var step in path)
                if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(step, out at))
                    return f.Default;
            return at;
        },
        value => Write(key, path, value, null))
    {
        Continue = value => Write(key, path, value, EditMerge.Key($"material/{key}/{string.Join('/', path)}")),
    };

    private static string Text(FieldSlot slot) => slot.Read() is { ValueKind: JsonValueKind.String } text ? text.GetString()! : "";

    private static void Write(string key, string[] path, object? value, string? merge)
    {
        var with = new Dictionary<string, object?> { ["key"] = key, ["path"] = path, ["value"] = Bridge.Plain(value ?? "") };
        if (merge is not null) with["merge"] = merge;
        Call("set_material", with);
    }
}
