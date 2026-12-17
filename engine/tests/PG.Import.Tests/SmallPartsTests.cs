using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Import.Unity;
using Xunit;

namespace PG.Import.Tests;

/// <summary>Отдельные части переноса из Unity. Перенесены 16.12 из Python-тестов (test_unity_trees, test_unity_fileids,
/// test_lod_screens, test_unity_particles, test_unity_scene) вместе с самим переносом.</summary>
public class SmallPartsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("pg-import-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    private string Glb(string name, string nodes, string tops)
    {
        var text = Encoding.UTF8.GetBytes($$"""{"asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": {{tops}}}], "nodes": {{nodes}}}""");
        var padded = text.Concat(Enumerable.Repeat((byte)' ', (4 - text.Length % 4) % 4)).ToArray();
        using var file = new MemoryStream();
        file.Write("glTF"u8);
        file.Write(BitConverter.GetBytes(2));
        file.Write(BitConverter.GetBytes(12 + 8 + padded.Length));
        file.Write(BitConverter.GetBytes(padded.Length));
        file.Write("JSON"u8);
        file.Write(padded);
        var path = Path.Combine(root, name);
        File.WriteAllBytes(path, file.ToArray());
        return path;
    }

    [Fact]
    public void Renderers_of_her_pine_tree()
    {
        // Pine_Tree_2.fbx: номера из её префаба Pine_Tree_2A — три уровня хвои и ствол
        var found = FileIds.RenderersOf(Glb("pine.glb", """[{"name": "Pine_Needles_LOD0"}, {"name": "Pine_Needles_LOD1"}, {"name": "Pine_Needles_LOD2"}, {"name": "Trunk_Pine"}]""", "[0, 1, 2, 3]"));
        Assert.Equal("Trunk_Pine", found[-490551697374693166]);
        Assert.Equal("Pine_Needles_LOD0", found[-6593642932665082029]);
        Assert.Equal("Pine_Needles_LOD1", found[-1548119736888028130]);
        Assert.Equal("Pine_Needles_LOD2", found[-3972697369547391303]);
    }

    [Fact]
    public void Single_top_node_is_the_root()
    {
        var found = FileIds.RenderersOf(Glb("one.glb", """[{"name": "Pine_Tree_2", "children": [1]}, {"name": "Trunk_Pine"}]""", "[0]"));
        Assert.Equal("Trunk_Pine", found[-490551697374693166]);
    }

    [Fact]
    public void Graph_settings_are_read()
    {
        var graph = Path.Combine(root, "G.shadergraph");
        string[] parts =
        [
            """{"m_ObjectId": "t", "m_AlphaClip": true, "m_RenderFace": 0, "m_SurfaceType": 0}""",
            """{"m_ObjectId": "b1", "m_Name": "SurfaceDescription.AlphaClipThreshold", "m_Slots": [{"m_Id": "s1"}]}""", """{"m_ObjectId": "s1", "m_Value": 0.3}""",
            """{"m_ObjectId": "b2", "m_Name": "SurfaceDescription.Smoothness", "m_Slots": [{"m_Id": "s2"}]}""", """{"m_ObjectId": "s2", "m_Value": 0.0}""",
            """{"m_ObjectId": "p", "m_DefaultReferenceName": "_MainColor"}""",
        ];
        File.WriteAllText(graph, string.Join("\n\n", parts.Select(p => JsonSerializer.Serialize(JsonDocument.Parse(p).RootElement, new JsonSerializerOptions { WriteIndented = true }))));
        var read = ShaderGraph.Read(graph)!;
        Assert.Equal((true, .3, true, false), (read.AlphaClip, read.Threshold, read.TwoSided, read.Transparent));
        Assert.Equal(["_MainColor"], read.Properties);
        Assert.Equal(1, read.Roughness(new JsonObject { ["_Smoothness"] = "0.5" }));      // .mat врёт, граф матовый
        File.WriteAllText(graph, """{"m_ObjectId": "t", "m_AlphaClip": false, "m_RenderFace": 2, "m_SurfaceType": 1}""");
        read = ShaderGraph.Read(graph)!;
        Assert.Equal((false, false, true), (read.AlphaClip, read.TwoSided, read.Transparent));
        Assert.Null(ShaderGraph.Read(Path.Combine(root, "Lit.shader")));
    }

    [Fact]
    public void Lod_edges_from_lod_group()
    {
        var group = UnityYaml.Parse("m_LODs:\n- screenRelativeHeight: 0.029\n");
        Assert.Equal([.029], UnityLods.FromLodGroup(group));
    }

    [Fact]
    public void Particle_prefabs_still_go_the_particle_way()
    {
        var plain = Path.Combine(root, "a.prefab");
        File.WriteAllText(plain, "%YAML 1.1\n--- !u!1 &1\nGameObject:\n  m_Name: a\n");
        Assert.False(ParticlePrefab.HasParticles(plain));
        File.WriteAllText(plain, "%YAML 1.1\n--- !u!198 &2\nParticleSystem:\n  lengthInSec: 1\n");
        Assert.True(ParticlePrefab.HasParticles(plain));
    }

    [Fact]
    public void Yaml_lists_links_wraps_and_escapes()
    {
        var raw = UnityYaml.Parse("  a: 1\n  b:\n  - {fileID: 5, guid: x}\n  - {fileID: 6}\n  c:\n  - d: 1\n    e:\n      f: 2\n  - d: 3\n  g: []\n  h: text: with colon\n");
        Assert.Equal("""{"a":"1","b":[{"fileID":"5","guid":"x"},{"fileID":"6"}],"c":[{"d":"1","e":{"f":"2"}},{"d":"3"}],"g":[],"h":"text: with colon"}""", raw.ToJsonString());
        Assert.Equal(("5", "x"), UnityYaml.Link(raw["b"]![0]));
        Assert.Equal(3, UnityYaml.Number("oops", 3));
        var wrapped = UnityYaml.Parse("a: {fileID: 1, guid: b,\n    type: 3}\nt: \"\\u041C\\u0438\n  \\u0440\\n2\"\nn: 5\n");
        Assert.Equal("""{"a":{"fileID":"1","guid":"b","type":"3"},"t":"Ми р\n2","n":"5"}""", wrapped.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [Fact]
    public void Her_own_lod_settings_stay()
    {
        var model = Path.Combine(root, "Pine.glb");
        File.WriteAllText(model, "glb");
        Assert.True(UnityLods.Apply(model, [.25, .125]));
        var settings = PG.Core.AssetMeta.Read(model)["import"]!;
        // с 17.12 — списком Lods: последний порог Unity — «не рисовать ниже», выше него — импостор
        Assert.Equal((25.0, true, 12.5), ((double)settings["Lods"]![0]!["Screen"]!, (bool)settings["Impostor"]!, (double)settings["Cull"]!));
        settings["Lods"]![0]!["Screen"] = 50;                    // её правка (свой список) — второй перенос не трогает
        PG.Core.AssetMeta.Write(model, new Dictionary<string, JsonNode?> { ["import"] = settings });
        Assert.False(UnityLods.Apply(model, [.1]));
        Assert.Equal(50, (double)PG.Core.AssetMeta.Read(model)["import"]!["Lods"]![0]!["Screen"]!);
    }
}
