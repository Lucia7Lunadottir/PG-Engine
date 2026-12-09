using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Новые «Свойства» на C#: строятся по описанию компонентов, правят объект через редактор.</summary>
public sealed class InspectorTests
{
    private sealed class Painter : IExtensionPainter
    {
        private sealed class Ruler : IUiMeasure
        {
            public float Advance(char letter, float size, bool bold, string font) => size / 2;

            public Vector2 Picture(string name) => default;
        }

        public IUiMeasure Measure { get; } = new Ruler();

        public object Show(UiDraw d) => new { box = new[] { d.Box.X, d.Box.Y, d.Box.Width, d.Box.Height }, text = d.Text };
    }

    /// <summary>Редактор понарошку: сцена в памяти, отвечает на вопросы и правки, как настоящий.</summary>
    private sealed class FakeEditor
    {
        public readonly JsonObject Scene = JsonNode.Parse("""
            {"lamp": {"name": "Лампа", "active": true, "folder": false, "parent": null, "components": {
                "Transform": {"Position": [1, 2, 3], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]},
                "Light": {"Type": "Directional", "Intensity": 2, "Range": 12, "CastShadows": true, "Target": ""}}},
             "box": {"name": "Ящик", "active": true, "folder": false, "parent": null, "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]}}},
             "face": {"name": "Лицо", "active": true, "folder": false, "parent": null, "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]},
                "BlendShapes": {"Weights": {"Smile": 0.5}}, "Chaser": {"Speed": 4}}},
             "ground": {"name": "Земля", "active": true, "folder": false, "parent": null, "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]},
                "Painter": {"Rules": [{"Layer": 2, "MinHeight": 0}]}}},
             "junk": {"name": "Мусор", "active": true, "folder": false, "parent": null, "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]},
                "Junk": {"Calls": [5, null, {"object": 7, "call": [], "value": {}}, {"object": "", "call": ""}], "Curve": "мусор", "Fade": [[0, 5, 1], ["a", "#ffffff", 1]],
                         "Faces": [1, 2], "Rules": [3, {"Layer": "x"}], "Mats": "нет"}}}}
            """)!.AsObject();
        public string Selected = "lamp";

        /// <summary>Переводы редактора — из его же файла, как отвечает настоящий.</summary>
        private static readonly Dictionary<string, string> Russian = ReadRussian();

        private static Dictionary<string, string> ReadRussian()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (Path.Combine(dir.FullName, "editor/pg_editor/locales/ru.json") is var file && File.Exists(file))
                    return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            return [];
        }
        public readonly List<string> Edits = [];
        private readonly Queue<string> input = new();
        public readonly List<JsonElement> Heard = [];
        public readonly ExtensionHost Host;

        public FakeEditor() => Host = new ExtensionHost(null, new Bridge(new Reader(input), new Writer(this)), "/project", new Painter());

        public void Say(object message)
        {
            input.Enqueue(JsonSerializer.Serialize(message));
            Host.Run();
        }

        private void Heard_(string line)
        {
            var m = JsonDocument.Parse(line).RootElement.Clone();
            Heard.Add(m);
            if (m.GetProperty("type").GetString() == "call") input.Enqueue(JsonSerializer.Serialize(Answer(m)));
        }

        private object Answer(JsonElement call)
        {
            string what = call.GetProperty("do").GetString()!;
            var with = call.GetProperty("with");
            string Id() => with.GetProperty("id").GetString()!;
            object? result = what switch
            {
                "selection" => Selected.Length > 0 ? new[] { Selected } : Array.Empty<string>(),
                "get" => Scene[Id()],
                "scene" => Scene.Select(p => new { id = p.Key, name = p.Value!["name"]!.GetValue<string>(), folder = false, components = Array.Empty<string>() }).ToArray(),
                "set" => Set(Id(), with),
                "rename" => Rename(Id(), with.GetProperty("name").GetString()!),
                "choices" => new[] { new[] { "Smile", "Smile" }, new[] { "Blink", "Blink" } },
                "switch_component" or "reset_component" or "move_component" or "add_component" or "remove_component" => Component(what, Id(), with),
                "copy_component" or "paste_component" or "open_code" => Note(what, with),
                "layers_and_tags" => new { layers = new[] { "Default", "Water" }, tags = new[] { "Player" } },
                "translate" => with.GetProperty("keys").EnumerateArray().ToDictionary(k => k.GetString()!, k => Russian.GetValueOrDefault(k.GetString()!, k.GetString()!)),
                "set_layer" => Patch(Id(), "layer", with.GetProperty("layer")),
                "set_tags" => Patch(Id(), "tags", with.GetProperty("tags")),
                _ => null,
            };
            return new { type = "reply", id = call.GetProperty("id").GetInt32(), ok = true, result };
        }

        private object? Set(string id, JsonElement with)
        {
            string component = with.GetProperty("component").GetString()!, field = with.GetProperty("field").GetString()!;
            Scene[id]!["components"]![component]![field] = JsonNode.Parse(with.GetProperty("value").GetRawText());
            Edits.Add($"{component}.{field}={with.GetProperty("value").GetRawText()}");
            return null;
        }

        private object? Component(string what, string id, JsonElement with)
        {
            string component = with.GetProperty("component").GetString()!;
            var parts = Scene[id]!["components"]!.AsObject();
            switch (what)
            {
                case "add_component":
                    parts[component] = new JsonObject();
                    break;
                case "remove_component":
                    parts.Remove(component);
                    break;
                case "switch_component":
                    Scene[id]!["off"] = with.GetProperty("on").GetBoolean() ? new JsonArray() : new JsonArray(component);
                    break;
            }
            Edits.Add($"{what}:{component}");
            return null;
        }

        private object? Note(string what, JsonElement with)
        {
            Edits.Add($"{what}:{with.GetProperty("component").GetString()}");
            return null;
        }

        private object? Patch(string id, string key, JsonElement value)
        {
            Scene[id]![key] = JsonNode.Parse(value.GetRawText());
            Edits.Add($"{key}={value.GetRawText()}");
            return null;
        }

        private object? Rename(string id, string name)
        {
            Scene[id]!["name"] = name;
            Edits.Add($"name={name}");
            return null;
        }

        private sealed class Reader(Queue<string> lines) : TextReader
        {
            public override string? ReadLine() => lines.TryDequeue(out var line) ? line : null;
        }

        private sealed class Writer(FakeEditor owner) : StringWriter
        {
            public override void WriteLine(string? value) => owner.Heard_(value!);
        }
    }

    private static readonly object Schema = new
    {
        RigidBody = new object[] { new { name = "Mass", kind = "float", @default = 1 } },
        Chaser = new object[] { new { name = "Speed", kind = "float", @default = 3 } },
        BlendShapes = new object[] { new { name = "Weights", kind = "shapes", @default = new { } } },
        Junk = new object[] { new { name = "Calls", kind = "event", @default = Array.Empty<object>() }, new { name = "Curve", kind = "ramp", @default = Array.Empty<object>() },
            new { name = "Fade", kind = "gradient", @default = Array.Empty<object>() }, new { name = "Faces", kind = "shapes", @default = new { } },
            new { name = "Rules", kind = "list", @default = Array.Empty<object>(), item = new object[] { new { name = "Layer", kind = "int", @default = 3 } } },
            new { name = "Mats", kind = "materials", @default = new { } } },
        Painter = new object[] { new { name = "Rules", kind = "list", @default = Array.Empty<object>(), item = new object[] {
            new { name = "Layer", kind = "int", @default = 3, min = 1, max = 8 }, new { name = "MinHeight", kind = "float", @default = -1000 } } } },
        Transform = new object[]
        {
            new { name = "Position", kind = "vec3", @default = new[] { 0, 0, 0 } },
            new { name = "Rotation", kind = "vec3", @default = new[] { 0, 0, 0 } },
            new { name = "Scale", kind = "vec3", @default = new[] { 1, 1, 1 } },
        },
        Light = new object[]
        {
            new { name = "Type", kind = "enum", @default = "Directional", options = new[] { "Directional", "Point", "Spot" } },
            new { name = "Intensity", kind = "float", @default = 1, min = 0 },
            new { name = "Range", kind = "float", @default = 12, when = new { Type = new[] { "Point", "Spot" } } },
            new { name = "Shadows", kind = "header", @default = "" },
            new { name = "CastShadows", kind = "bool", @default = true },
            new { name = "Target", kind = "curve", @default = "" },
        },
    };

    private const string View = "builtin:inspector";

    private static (FakeEditor Editor, Inspector.InspectorWindow Window) Open()
    {
        var editor = new FakeEditor();
        editor.Say(new { type = "schema", components = Schema, groups = new { Transform = new[] { "other", "Прочее" }, Light = new[] { "render", "Рисование" }, RigidBody = new[] { "physics", "Физика" }, Chaser = new[] { "scripts", "Скрипты" } } });
        editor.Say(new { type = "open", name = "inspector", view = View });
        editor.Say(new { type = "size", view = View, width = 420, height = 900 });
        return (editor, Window(editor));
    }

    private static Inspector.InspectorWindow Window(FakeEditor editor) => (Inspector.InspectorWindow)editor.Host.WindowOf(View)!;

    private static List<string> Shown(FakeEditor editor) =>
        [.. editor.Heard.Last(m => m.GetProperty("type").GetString() == "draws").GetProperty("draws").EnumerateArray().Select(d => d.GetProperty("text").GetString() ?? "").Where(t => t.Length > 0)];

    [Fact]
    public void BuildsCardsAndFieldsFromTheSchema()
    {
        var (editor, window) = Open();
        var root = window.rootVisualElement;
        var shown = Shown(editor);
        Assert.Contains("▾ Transform", shown);
        Assert.Contains("▾ Light", shown);
        Assert.Contains("Intensity", shown);
        Assert.Contains("Cast Shadows", shown);                       // имя поля — словами, как в Unity
        Assert.Equal(new Vector3(1, 2, 3), root.Q<Vector3Field>()!.value);
        Assert.Equal(2f, root.Query<FloatField>().First(f => f.label == "Intensity").value);
        Assert.Equal("Directional", root.Query<Inspector.ComponentCard>().ElementAt(1).Q<DropdownField>()!.value);
        Assert.Equal("Лампа", root.Q<TextField>()!.value);
        Assert.Contains("Target — пока в старых «Свойствах»", shown);    // чего ещё не умеет — говорит прямо
        Assert.DoesNotContain("Range", shown);                        // только у ламп Point и Spot
    }

    [Fact]
    public void EditsGoThroughTheEditorAndRulesFollow()
    {
        var (editor, window) = Open();
        var root = window.rootVisualElement;
        root.Query<FloatField>().First(f => f.label == "Intensity").value = 5;
        root.Query<Inspector.ComponentCard>().ElementAt(1).Q<DropdownField>()!.value = "Point";
        root.Q<TextField>()!.value = "Фонарь";
        Assert.Equal(["Light.Intensity=5", "Light.Type=\"Point\"", "name=Фонарь"], editor.Edits);
        editor.Say(new { type = "changed" });
        Assert.Contains("Range", Shown(editor));                      // стала точечной — появилась дальность
        editor.Scene["lamp"]!["components"]!["Light"]!["Intensity"] = 9;   // поменяли в другом месте
        editor.Say(new { type = "changed" });
        Assert.Equal(9f, root.Query<FloatField>().First(f => f.label == "Intensity").value);
    }

    [Fact]
    public void SelectionRebuildsAndNothingSelectedIsSaid()
    {
        var (editor, window) = Open();
        editor.Selected = "box";
        editor.Say(new { type = "selection" });
        Assert.DoesNotContain("▾ Light", Shown(editor));
        Assert.Equal("Ящик", window.rootVisualElement.Q<TextField>()!.value);
        editor.Selected = "";
        editor.Say(new { type = "selection" });
        Assert.Contains("Выделите что-нибудь, и здесь появятся свойства.", Shown(editor));
    }

    [Fact]
    public void CardSwitchActionsAndAddComponent()
    {
        var (editor, window) = Open();
        var root = window.rootVisualElement;
        var light = root.Query<Inspector.ComponentCard>().ElementAt(1);
        light.Q(className: "pg-card-head")!.Q<Toggle>()!.value = false;                     // галочка в заголовке
        Click(light.Query<Button>().First(b => b.text == "Ниже"));
        Assert.Equal(["switch_component:Light", "move_component:Light"], editor.Edits);
        Assert.DoesNotContain(root.Query<Inspector.ComponentCard>().First().Query<Button>(), b => b.text == "Убрать компонент");   // Transform не убирают
        var add = root.Q<Inspector.AddComponentPanel>()!;
        Click(add.Query<Button>().First(b => b.text == "＋ Добавить компонент"));
        Assert.Contains(add.Query<Label>(), l => l.text == "Физика");
        Assert.DoesNotContain(add.Query<Button>(), b => b.text == "Light");  // уже есть
        add.Q<TextField>()!.value = "rigid";
        Click(add.Query<Button>().First(b => b.text == "Rigid Body"));
        Assert.Equal("add_component:RigidBody", editor.Edits[^1]);
        editor.Say(new { type = "changed" });
        Assert.Contains("▾ Rigid Body", Shown(editor));                   // компонент добавился — карточка появилась
    }

    /// <summary>Нажать на кнопку так, как это делает щелчок мыши: событие узла.</summary>
    private static void Click(Button button) => typeof(PG.Pages.UiElement).GetMethod("Click", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(button.Node, null);

    [Fact]
    public void BlendShapeSlidersWriteTheWholeWeights()
    {
        var (editor, window) = Open();
        editor.Selected = "face";
        editor.Say(new { type = "selection" });
        editor.Say(new { type = "changed" });
        var shapes = window.rootVisualElement.Q<Inspector.ShapesField>()!;
        var sliders = shapes.Query<Slider>().ToList();
        Assert.Equal(["Smile", "Blink"], sliders.Select(s => s.label));
        Assert.Equal(.5f, sliders[0].value);                          // прочитано из сцены
        sliders[1].value = 1;
        Assert.Equal("""BlendShapes.Weights={"Smile":0.5,"Blink":1}""", editor.Edits[^1]);
    }

    [Fact]
    public void ListRowsUseTheSameFieldsAndWriteTheWholeList()
    {
        var (editor, window) = Open();
        editor.Selected = "ground";
        editor.Say(new { type = "selection" });
        editor.Say(new { type = "changed" });
        var list = window.rootVisualElement.Q<Inspector.ListField>()!;
        Assert.Contains(list.Query<Label>(), l => l.text == "#1");
        var layer = list.Query<IntegerField>().Single();
        Assert.Equal(2, layer.value);                                    // прочитано из строки
        layer.value = 5;
        Assert.Equal("""Painter.Rules=[{"Layer":5,"MinHeight":0}]""", editor.Edits[^1]);
        Click(list.Query<Button>().First(b => b.text == "＋ Добавить строку"));
        Assert.Equal("""Painter.Rules=[{"Layer":5,"MinHeight":0},{"Layer":3,"MinHeight":-1000}]""", editor.Edits[^1]);
        editor.Say(new { type = "changed" });
        Assert.Equal(2, list.Query<IntegerField>().Count());              // строк стало две — перестроился
        Click(list.Query<Button>().Where(b => b.text == "✕").First());
        Assert.Equal("""Painter.Rules=[{"Layer":3,"MinHeight":-1000}]""", editor.Edits[^1]);
    }

    [Fact]
    public void BrokenValuesAreShownAsEmptyNotAsAnError()
    {
        var (editor, window) = Open();
        editor.Selected = "junk";
        editor.Say(new { type = "selection" });
        editor.Say(new { type = "changed" });
        var root = window.rootVisualElement;
        Assert.NotNull(root.Q<Inspector.EventField>());                   // карточка построилась целиком
        Assert.NotNull(root.Q<Inspector.RampField>());
        Assert.NotNull(root.Q<Inspector.GradientField>());
        Assert.NotNull(root.Q<Inspector.ListField>());
        Assert.DoesNotContain(editor.Heard, m => m.GetProperty("type").GetString() == "error");
    }

    [Fact]
    public void ScriptComponentShowsItsFileAndCardCopiesAndPastes()
    {
        var (editor, window) = Open();
        editor.Selected = "face";
        editor.Say(new { type = "selection" });
        editor.Say(new { type = "changed" });
        var chaser = window.rootVisualElement.Query<Inspector.ComponentCard>().First(c => c.Query<Button>().Any(b => b.text == "Chaser.cs"));
        Click(chaser.Query<Button>().First(b => b.text == "Chaser.cs"));          // как в Unity: строка Script открывает код
        Click(chaser.Query<Button>().First(b => b.text == "Скопировать значения"));
        Click(chaser.Query<Button>().First(b => b.text == "Вставить значения"));
        Assert.Equal(["open_code:Chaser", "copy_component:Chaser", "paste_component:Chaser"], editor.Edits);
        var shapes = window.rootVisualElement.Query<Inspector.ComponentCard>().First(c => c.Query<Inspector.ShapesField>().Any());
        Assert.DoesNotContain(shapes.Query<Button>(), b => b.text == "Открыть код");    // встроенный компонент — кода нет
    }

    [Fact]
    public void LayerAndTagsUnderTheName()
    {
        var (editor, window) = Open();
        var row = window.rootVisualElement.Q<Inspector.LayerRow>()!;
        var layer = row.Q<DropdownField>()!;
        Assert.Equal("Default", layer.value);
        layer.value = "Water";
        Assert.Equal("layer=\"Water\"", editor.Edits[^1]);
        Click(row.Query<Button>().First(b => b.text == "—"));              // теги: пока нет ни одного
        row.Query<Toggle>().First(t => t.label == "Player").value = true;
        Assert.Equal("tags=[\"Player\"]", editor.Edits[^1]);
    }
}
