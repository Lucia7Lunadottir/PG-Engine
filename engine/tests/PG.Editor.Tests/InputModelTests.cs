using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Управление на C# — как у Python (Data/input.python.json, 16.12): набор по умолчанию, старый файл, запись, назначения.</summary>
public class InputModelTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? node) => PyJson.Write(node);

    private static JsonArray A(IEnumerable<JsonNode?> items) => new([.. items]);

    [Fact]
    public void Actions_files_and_code_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "input.python.json")))!;
        Assert.Equal(W(p["defaults"]), W(InputModel.Defaults()));
        Assert.Equal((string?)p["csharp_defaults"], InputModel.CSharp(InputModel.Defaults()));
        var folder = Directory.CreateTempSubdirectory("pg-input").FullName;
        try
        {
            var assets = ProjectLayout.Prepare(folder);
            File.WriteAllText(Path.Combine(folder, "ProjectSettings", InputModel.File), p["old"]!.ToJsonString());
            var loaded = InputModel.Load(assets);
            Assert.Equal(W(p["loaded"]), W(loaded));
            Assert.Equal(W(p["maps"]), W(A(InputModel.Maps(loaded).Select(m => (JsonNode?)m))));
            InputModel.Save(assets, loaded);
            Assert.Equal((string?)p["saved_file"], File.ReadAllText(Path.Combine(folder, "ProjectSettings", InputModel.File)));
            Assert.Equal((string?)p["code_file"], File.ReadAllText(Path.Combine(folder, "Library", "GameInput.g.cs")));
            File.WriteAllText(Path.Combine(folder, "ProjectSettings", InputModel.File), """{"actions": [{"name": "A", "type": "Nope", "bindings": []}]}""");
            Assert.Throws<FormatException>(() => InputModel.Load(assets));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Bindings_types_lists_and_best_control_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "input.python.json")))!;
        var samples = p["samples"]!.AsArray().Select(s => (JsonObject)s!).ToList();
        Assert.Equal(W(p["kind_of"]), W(A(samples.Select(s => (JsonNode?)InputBindings.KindOf(s)))));
        Assert.Equal(W(p["parts"]), W(A(samples.Select(s => (JsonNode?)A(InputBindings.Parts(s).Select(x => (JsonNode?)new JsonArray(x.Key, x.Path)))))));
        string[] kinds = [InputBindings.Plain, InputBindings.Axis, InputBindings.Vector, InputBindings.Mod1, InputBindings.Mod2];
        Assert.Equal(W(p["convert"]), W(A(samples.Select(s => (JsonNode?)A(kinds.Select(k => (JsonNode?)InputBindings.Convert(s, k)))))));
        Assert.Equal(W(p["device"]), W(A(new[] { "Key/W", "Mouse/Left", "Weird/X", "" }.Select(x => (JsonNode?)InputBindings.Device(x)))));
        Assert.Equal(W(p["titles"]), W(A(new[] { ("axis", "left"), ("axis", "right"), ("vector", "up"), ("mod1", "with") }.Select(t => (JsonNode?)InputBindings.PartTitle(t.Item1, t.Item2)))));
        var action = (JsonObject)p["action"]!;
        JsonObject With(Action<JsonObject> change) { var a = (JsonObject)action.DeepClone(); change(a); return a; }
        var variants = new[] { action, With(a => a["type"] = "Button"), With(a => { a["pass"] = true; a["control"] = "Stick"; }), With(a => a["type"] = "Weird") };
        Assert.Equal(W(p["types"]), W(A(variants.Select(a => (JsonNode?)new JsonArray(InputBindings.ActionType(a), InputBindings.ControlType(a))))));
        Assert.Equal(W(p["with_types"]), W(A(new[] { ("Button", "Key"), ("Value", "Stick"), ("PassThrough", "Touch"), ("Value", "Bone") }.Select(t => (JsonNode?)InputBindings.WithTypes(action, t.Item1, t.Item2)))));
        var procs = (JsonArray)p["procs"]!;
        Assert.Equal(W(p["lists"]), W(new JsonArray(InputBindings.Added(procs, "Scale", InputBindings.Processors), InputBindings.Moved(procs, 0, 1), InputBindings.Moved(procs, 1, 1),
            InputBindings.Changed(procs, 0, "max", 2.0), InputBindings.Removed(procs, 0), InputBindings.Added([], "MultiTap", InputBindings.Interactions))));
        var controls = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated/input_controls.json"))))!;
        var known = InputModel.ControlKinds(controls);
        var best = p["paths"]!.AsArray().Select(list => (JsonNode?)A(new string?[] { null, "Button", "Vector2", "Axis" }
            .Select(t => (JsonNode?)InputModel.Best(known, list!.AsArray().Select(x => (string)x!), t))));
        Assert.Equal(W(p["best"]), W(A(best)));
    }
}
