using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Готовые объекты меню «Создать» (перенос с editor core/presets.py): имя → компоненты и нестандартные значения. Таблица —
/// данные (Core/Presets.json, встроена в сборку), а не код: новый пункт меню — строка там. Заготовки с детьми (точки
/// сплайна, камеры менеджера) и стартовая сцена нового проекта — тоже отсюда; элементы интерфейса — <see cref="UiPresets"/>.
/// </summary>
public sealed class Presets(SchemaRules rules)
{
    private static readonly JsonObject Tables = Load();

    private static JsonObject Load()
    {
        using var stream = typeof(Presets).Assembly.GetManifestResourceStream("PG.Editor.Core.Presets.json")!;
        return (JsonObject)JsonNode.Parse(stream)!;
    }

    public static readonly string[] Heroes = ["ThirdPersonMovement", "FirstPersonMovement"];

    /// <summary>Группа меню → {имя: [название объекта, компоненты]} (группа ui — элементы интерфейса).</summary>
    public static JsonObject Groups => (JsonObject)Tables["groups"]!;

    public static JsonObject Elements => (JsonObject)Tables["elements"]!;

    public static IEnumerable<string> Environment => Tables["environment"]!.AsArray().Select(e => (string)e!);

    /// <summary>Заготовка по имени: [название, компоненты]; ui — из элементов.</summary>
    public static JsonArray? Find(string preset) =>
        Groups.Select(g => g.Value![preset]).FirstOrDefault(p => p is not null) as JsonArray ?? Elements[preset] as JsonArray;

    /// <summary>Запись объекта по образцу — ещё не в сцене. Поля компонентов — по умолчанию плюс образец (Transform первым).</summary>
    public JsonObject Make(Document doc, string preset, string? parent = null)
    {
        var spec = Find(preset) ?? throw new KeyNotFoundException(preset);
        var parts = Records.Merge(new JsonObject { ["Transform"] = new JsonObject() }, spec[1]!.Map());
        var components = new JsonObject();
        foreach (var (c, values) in parts) components[c] = Records.Merge(rules.Defaults(c), values!.Map());
        return Record(doc, (string)spec[0]!, parent, components);
    }

    /// <summary>Пустая запись объекта: имя, родитель, включён, в конце списка.</summary>
    public static JsonObject Record(Document doc, string name, string? parent, JsonObject components, bool folder = false) => new()
    {
        ["name"] = name, ["parent"] = parent, ["active"] = true, ["folder"] = folder, ["order"] = Document.OrderValue(doc.NextOrder("scene"), doc.WholeOrders("scene")), ["components"] = components,
    };

    /// <summary>Пункт меню «Создать»: объект, элемент интерфейса или образец с детьми — одной отменой. Возвращает id корня.</summary>
    public string Create(Document doc, string preset, string? parent = null)
    {
        if (Elements.ContainsKey(preset)) return new UiPresets(rules).Create(doc, preset, parent);
        if (Tables["children"]![preset] is not JsonArray children) return SceneOps.Add(doc, Make(doc, preset, parent));
        var root = Document.NewId();
        var records = new Dictionary<string, JsonObject?> { [root] = Make(doc, preset, parent) };
        int n = 1;
        foreach (var child in children)
        {
            var item = Make(doc, (string)child![0]!, root);
            item["name"] = child[1]!.DeepClone();
            item["order"] = Document.OrderValue(Section.Number(records[root]!["order"])!.Value + n, records[root]!["order"]!.ToJsonString().IndexOfAny(['.', 'e']) < 0);
            item["components"]!["Transform"]!["Position"] = new JsonArray([.. child[2]!.AsArray().Select(v => (JsonNode)Section.Number(v)!.Value)]);
            records[Document.NewId()] = item;
            n++;
        }
        doc.Edit("edit.create", "scene", records);
        doc.Select("scene", [root]);
        return root;
    }

    /// <summary>Выделить то, что в сцене одно на всех (небо, туман); нет — создать.</summary>
    public string FindOrCreate(Document doc, string preset)
    {
        var component = Find(preset)![1]!.Map().First().Key;
        var found = doc.Data["scene"].Where(e => e.Value!["components"]!.AsObject().ContainsKey(component)).Select(e => e.Key).FirstOrDefault();
        if (found is null) return Create(doc, preset);
        doc.Select("scene", [found]);
        return found;
    }

    /// <summary>Сцена, с которой начинается новый проект: 3d или empty.</summary>
    public JsonObject Starter(Document doc, string template = "3d")
    {
        var all = Tables["starter"]!.AsArray();
        int count = Tables["templates"]![template] is JsonValue c ? (int)c : (int)Tables["templates"]!["3d"]!;
        var scene = new JsonObject();
        for (int order = 0; order < Math.Min(count, all.Count); order++)
        {
            var (preset, position, rotation) = ((string)all[order]![0]!, all[order]![1]!, all[order]![2]!);
            var item = Make(doc, preset);
            item["order"] = order;
            var transform = item["components"]!["Transform"]!.Map();
            transform["Position"] = position.DeepClone();
            transform["Rotation"] = rotation.DeepClone();
            if (preset == "plane")
            {
                item["name"] = "Ground";
                item["components"]!["MeshRenderer"]!["Color"] = "#8a9a7b";
            }
            scene[Document.NewId()] = item;
        }
        return new JsonObject { ["scene"] = scene };
    }
}
