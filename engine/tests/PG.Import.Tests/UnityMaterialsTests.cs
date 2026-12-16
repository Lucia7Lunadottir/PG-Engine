using PG.Core;
using System.Text.Json.Nodes;
using PG.Import;
using PG.Import.Unity;
using Xunit;

namespace PG.Import.Tests;

/// <summary>
/// Материал Unity → .pgmat. Перенос с Python (core/unity/unity_materials.py) сверен 16.12 на всех 218 материалах её
/// WWT-Mechanics: файлы совпали целиком. Здесь — маленький проект Unity во временной папке.
/// </summary>
public class UnityMaterialsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("pg-import-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    private string Unity(string relative, string text, string guid)
    {
        var path = Path.Combine(root, "Unity", "Assets", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");
        return path;
    }

    [Fact]
    public void Leaf_material_becomes_cutout_with_its_texture_and_color()
    {
        Unity("Textures/Leaf.png", "png", "aaa1");
        Unity("Materials/Leaf.mat", """
            %YAML 1.1
            --- !u!21 &2100000
            Material:
              m_Name: Leaf
              m_SavedProperties:
                m_TexEnvs:
                - _BaseMap:
                    m_Texture: {fileID: 2800000, guid: aaa1, type: 3}
                    m_Scale: {x: 2, y: 2}
                m_Floats:
                - _AlphaClip: 1
                - _Cutoff: 0.3
                - _Cull: 0
                - _Smoothness: 0.25
                m_Colors:
                - _BaseColor: {r: 0.5, g: 1, b: 0, a: 1}
                - _EmissionColor: {r: 2, g: 0, b: 0, a: 1}
            """, "bbb2");
        var project = Path.Combine(root, "Game");
        var defaults = new FieldDefaults(new JsonObject { ["Outline"] = new JsonObject { ["kind"] = "float", ["default"] = 0 } });
        var made = new UnityMaterials(new Bringer(UnityFiles.Of(Path.Combine(root, "Unity", "Assets")), project), project, defaults).Make("bbb2");
        Assert.Equal("Materials/Leaf.pgmat", made);
        var mat = ProjectJson.Read(Path.Combine(project, made));
        Assert.Equal("Textures/Leaf.png", (string?)mat["Texture"]);
        Assert.True(File.Exists(Path.Combine(project, "Textures/Leaf.png")));
        Assert.Equal(2, (double)mat["Tiling"]!);
        Assert.Equal("Cutout", (string?)mat["Blend"]);
        Assert.Equal(.3, (double)mat["Cutoff"]!, 6);
        Assert.True((bool)mat["TwoSided"]!);
        Assert.Equal(.75, (double)mat["Roughness"]!, 6);
        Assert.Equal("#80ff00", (string?)mat["Color"]);
        Assert.Equal("#ff0000", (string?)mat["Emission"]);
        Assert.Equal(2, (double)mat["EmissionPower"]!);
        Assert.Equal(0, (double)mat["Outline"]!);          // недостающее — значение по умолчанию со страницы схемы
    }
}
