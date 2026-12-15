using System.Text.Json.Nodes;
using PG.Import.Unity;
using Xunit;

namespace PG.Import.Tests;

/// <summary>
/// Разбор YAML Unity на C#. Перенос с Python (core/unity/unity_yaml.py) сверен 16.12 на 400 её файлах (WWT-Mechanics,
/// narfi-s-adventures): результат совпал целиком. Здесь — случаи, на которых легко ошибиться.
/// </summary>
public class UnityYamlTests
{
    private const string Prefab = """
        %YAML 1.1
        %TAG !u! tag:unity3d.com,2011:
        --- !u!1 &100
        GameObject:
          m_Name: Pine
          m_Component:
          - component: {fileID: 200}
          - component: {fileID: 300}
        --- !u!4 &200
        Transform:
          m_LocalPosition: {x: 1, y: 2.5, z: -3}
          m_Children: []
        --- !u!114 &300
        MonoBehaviour:
          m_Text: "Привет,\nмир А"
          m_Long: это длинная строка,
            которую Unity перенесла
        """;

    [Fact]
    public void Documents_by_number_with_their_kind()
    {
        var all = UnityYaml.Documents(Prefab);
        Assert.Equal(["100", "200", "300"], all.Keys);
        Assert.Equal("4", all["200"].Kind);
        Assert.Equal(["4"], UnityYaml.Documents(Prefab, "4").Values.Select(d => d.Kind));
    }

    [Fact]
    public void Lists_links_and_vectors()
    {
        var game = UnityYaml.Documents(Prefab)["100"].Body;
        Assert.Equal("Pine", UnityYaml.Text(game["m_Name"]));
        var parts = game["m_Component"]!.AsArray();
        Assert.Equal(("300", ""), UnityYaml.Link(parts[1]!["component"]));
        var place = UnityYaml.Documents(Prefab)["200"].Body;
        Assert.Equal([1, 2.5, -3], UnityYaml.Vector(place["m_LocalPosition"]));
        Assert.Empty(place["m_Children"]!.AsArray());
    }

    [Fact]
    public void Quoted_escapes_and_wrapped_lines()
    {
        var text = UnityYaml.Documents(Prefab)["300"].Body;     // строка заголовка записи («MonoBehaviour:») пропускается, как в Python
        Assert.Equal("Привет,\nмир А", UnityYaml.Text(text["m_Text"]));
        Assert.Equal("это длинная строка, которую Unity перенесла", UnityYaml.Text(text["m_Long"]));
    }

    [Fact]
    public void File_ids_like_unity()
    {
        // её Pine_Tree_2.fbx: корень модели и его Transform — номера из её префаба (unity_graph.py)
        Assert.Equal(919132149155446097, FileIds.FileId("GameObject", "//RootNode/root"));
        Assert.Equal(-8679921383154817045, FileIds.FileId("Transform", "//RootNode/root/Transform"));
        Assert.Equal(-6093869277835936893, FileIds.FileId("MeshRenderer", "//RootNode/root/Ветки_LOD0/MeshRenderer"));
    }
}
