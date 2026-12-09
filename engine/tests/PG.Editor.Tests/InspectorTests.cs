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
             "box": {"name": "Ящик", "active": true, "folder": false, "parent": null, "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]}}}}
            """)!.AsObject();
        public string Selected = "lamp";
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
        editor.Say(new { type = "schema", components = Schema });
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
        Assert.Equal("Directional", root.Q<DropdownField>()!.value);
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
        root.Q<DropdownField>()!.value = "Point";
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
        Assert.Contains("Ничего не выбрано", Shown(editor));
    }
}
