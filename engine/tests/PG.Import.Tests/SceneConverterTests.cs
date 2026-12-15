using System.Text.Json.Nodes;
using PG.Import;
using PG.Import.Unity;
using Xunit;

namespace PG.Import.Tests;

/// <summary>
/// Сцена Unity → записи нашей сцены. Перенос с Python (core/unity/unity_scene.py и части) сверен 16.12 на 66 сценах и
/// префабах её WWT-Mechanics: записи совпали, кроме исправленного — приоритет Cinemachine 0 Python превращал в 10.
/// </summary>
public class SceneConverterTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("pg-import-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    private static ComponentSchema Schema() => new(new JsonObject
    {
        ["Transform"] = new JsonObject { ["Position"] = new JsonObject { ["kind"] = "vec3", ["default"] = new JsonArray(0, 0, 0) } },
        ["VirtualCamera"] = new JsonObject { ["Priority"] = new JsonObject { ["kind"] = "int", ["default"] = 10 } },
        ["Light"] = new JsonObject { ["Range"] = new JsonObject { ["kind"] = "float", ["default"] = 10 } },
    });

    [Fact]
    public void Light_under_a_parent_with_its_place_and_turn()
    {
        var assets = Path.Combine(root, "Unity", "Assets");
        Directory.CreateDirectory(assets);
        var scene = Path.Combine(assets, "Main.unity");
        File.WriteAllText(scene, """
            %YAML 1.1
            --- !u!1 &10
            GameObject:
              m_Name: Lamps
              m_IsActive: 1
            --- !u!4 &11
            Transform:
              m_GameObject: {fileID: 10}
              m_LocalPosition: {x: 0, y: 0, z: 0}
              m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
              m_LocalScale: {x: 1, y: 1, z: 1}
              m_Father: {fileID: 0}
              m_Children:
              - {fileID: 21}
            --- !u!1 &20
            GameObject:
              m_Name: Sun
              m_IsActive: 0
            --- !u!4 &21
            Transform:
              m_GameObject: {fileID: 20}
              m_LocalPosition: {x: 1, y: 2, z: 3}
              m_LocalRotation: {x: 0, y: 0.7071068, z: 0, w: 0.7071068}
              m_LocalScale: {x: 1, y: 1, z: 1}
              m_Father: {fileID: 11}
              m_Children: []
            --- !u!108 &22
            Light:
              m_GameObject: {fileID: 20}
              m_Type: 1
              m_Color: {r: 1, g: 0.5, b: 0, a: 1}
              m_Intensity: 2
            --- !u!999 &23
            Strange:
              m_GameObject: {fileID: 20}
            """);
        var setup = new ImportSetup(UnityFiles.Of(assets), Path.Combine(root, "Game"), Schema(), new FieldDefaults([]));
        var (items, lost) = new SceneConverter(scene, setup).Run();
        var all = items.Select(p => (Id: p.Key, Item: p.Value!.AsObject())).OrderBy(p => (int)p.Item["order"]!).ToList();
        Assert.Equal(["Lamps", "Sun"], all.Select(p => (string?)p.Item["name"]));
        var sun = all[1].Item;
        Assert.Equal(all[0].Id, (string?)sun["parent"]);
        Assert.False((bool)sun["active"]!);
        var place = sun["components"]!["Transform"]!;
        Assert.Equal([1, 2, -3], place["Position"]!.AsArray().Select(v => (double)v!));     // ось Z у Unity — наоборот
        Assert.Equal(-90, (double)place["Rotation"]![1]!, 3);
        var light = sun["components"]!["Light"]!;
        Assert.Equal("Directional", (string?)light["Type"]);
        Assert.Equal("#ff8000", (string?)light["Color"]);
        Assert.Equal(10, (double)light["Range"]!);
        Assert.Equal(1, lost["Unity 999"]);                 // непонятное — в потерянное, не молча
    }

    [Fact]
    public void Whole_number_field_keeps_a_value_that_came_as_a_fraction()
    {
        var filled = Schema().Of("VirtualCamera").Fill(new JsonObject { ["Priority"] = 0.0 });
        Assert.Equal(0, (long)filled["Priority"]!);
    }
}
