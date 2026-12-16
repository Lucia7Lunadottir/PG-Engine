using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Свои типы, интерфейсы и кружки узлов «Логики» на C# — как у Python (Data/logic.python.json, 16.12).</summary>
public class LogicCatalogTests
{
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    private static string W(JsonNode? n) => PyJson.Write(n);

    private static JsonArray Pairs(JsonObject o) => [.. o.Select(e => (JsonNode)new JsonArray(e.Key, e.Value?.DeepClone()))];

    [Fact]
    public void Types_interfaces_and_ports_like_python()
    {
        var p = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "logic.python.json")))!;
        var rules = new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated")));
        var project = Directory.CreateTempSubdirectory("pg-logic").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(project, "Logic/Sub"));
            void Put(string n, string text) => File.WriteAllText(Path.Combine(project, n), text);
            Put("Logic/State.pgtype", """{"kind": "enum", "values": ["Idle", "Run", "Run", " ", "3d", "a b"]}""");
            Put("Logic/Sub/Stats.pgtype", """{"kind": "struct", "fields": [{"Name": "Hp", "Type": "float"}, {"Name": "1x", "Type": "int"}, {"Name": "Clip", "Type": "Timeline"}, "junk"]}""");
            Put("Logic/Broken.pgtype", "{nope");
            Put("Logic/Use.pginterface", """{"methods": [{"Name": "Interact", "Takes": "Object"}, {"Name": "Ping", "Takes": "weird"}, {"Name": ""}, "x"]}""");
            Put("Logic/Bad.pginterface", "[");
            var catalog = new LogicCatalog();
            var types = new JsonObject();
            foreach (var (k, v) in catalog.TypesIn(project)) types[k] = v.DeepClone();
            Assert.Equal(W(p["types"]), W(types));
            var faces = new JsonObject();
            foreach (var (k, v) in catalog.InterfacesIn(project)) faces[k] = v.DeepClone();
            Assert.Equal(W(p["interfaces"]), W(faces));
            catalog.UseCode((JsonObject)p["raw_code"]!);
            var known = new JsonObject();
            foreach (var (k, v) in catalog.Types) known[k] = v.DeepClone();
            Assert.Equal(W(p["known"]), W(known));
            Assert.Equal(p["namespaces"]!.AsArray().Select(x => (string)x!), catalog.Namespaces());
            Assert.Equal(p["enums"]!.AsArray().Select(x => (string)x!), catalog.Enums());
            Assert.Equal(p["structs"]!.AsArray().Select(x => (string)x!), catalog.Structs());
            Assert.Equal(W(p["members"]), W(new JsonArray([.. catalog.Members("Stats").Select(m => (JsonNode)new JsonArray(m.Name, m.Type))])));
            foreach (var (name, text) in p["code"]!.AsObject()) Assert.Equal((string?)text, catalog.TypeCode(name, catalog.Types[name]));
            foreach (var (name, text) in p["face_code"]!.AsObject()) Assert.Equal((string?)text, LogicCatalog.InterfaceCode(name, catalog.Interfaces[name]));
            catalog.UseScripts((JsonObject)JsonNode.Parse("""{"Mover": {"Go": [[["speed", "float"], ["far", "int"]], "bool"]}, "Door": {"Open": [[], "none"]}}""")!);
            var items = (JsonObject)p["items"]!;
            Assert.Equal(W(p["promised"]), W(new JsonArray([.. catalog.Promised(items, items["imp"]!.Map()).Select(x => (JsonNode)new JsonArray(x.Method, x.Drawn))])));
            var door = (JsonObject)JsonNode.Parse("""{"x": {"type": "Method", "values": {"Name": "Shut", "Takes": "bool"}}}""")!;
            Assert.Equal(W(p["changed"]), W(new JsonArray(catalog.Remember("Door", door), catalog.Remember("Door", door))));
            var ports = new LogicPorts(rules, catalog);
            foreach (var (id, expected) in p["ports"]!.AsObject())
            {
                var (ins, outs) = ports.Ports("logic", items[id]!.Map(), items);
                Assert.True(W(expected) == W(new JsonArray(Pairs(ins), Pairs(outs))), $"{id}: python {PyJson.Line(expected)}, c# {PyJson.Line(new JsonArray(Pairs(ins), Pairs(outs)))}");
            }
            var shader = (JsonObject)p["shader"]!;
            foreach (var (id, expected) in p["shader_ports"]!.AsObject())
            {
                var (ins, outs) = ports.Ports("shader", shader[id]!.Map(), shader);
                Assert.Equal(W(expected), W(new JsonArray(Pairs(ins), Pairs(outs))));
            }
            foreach (var (type, expected) in p["plain"]!.AsObject())
            {
                var (ins, outs) = ports.Ports("logic", new JsonObject { ["type"] = type, ["values"] = new JsonObject() }, []);
                Assert.Equal(W(expected), W(new JsonArray(Pairs(ins), Pairs(outs))));
            }
            Assert.Equal(p["clean"]!.AsArray().Select(x => (string)x!), new[] { "a b", "3d", "", "ёж!" }.Select(x => LogicCatalog.Clean(x)));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }
}
