using PG.Import.Unity;
using Xunit;

namespace PG.Import.Tests;

/// <summary>
/// 18.12: её меню из сцены Menu.unity (World without Time) переносилось наполовину. Вариант префаба брался из Samples~
/// пакета вместо её копии в Assets/Samples, добавленные в варианте объекты вставали в конец, «©» превращалось в «xA9».
/// </summary>
public sealed class VariantImportTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "pg-variant-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private void Put(string relative, string text, string guid)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n");
    }

    [Fact]
    public void Copy_in_Assets_wins_and_folders_with_tilde_are_skipped()
    {
        const string guid = "6ebe635b66a6502468ed26b68b16b5ba";
        Put("Library/PackageCache/com.pg.menu@1/Samples~/Menu.prefab", "", guid);
        Put("Assets/Samples/Menu/Menu.prefab", "", guid);
        Put("Library/PackageCache/com.pg.menu@1/Samples~/Only.prefab", "", "11111111111111111111111111111111");
        var files = UnityFiles.Of(Path.Combine(root, "Assets"));
        Assert.Equal(Path.Combine(root, "Assets/Samples/Menu/Menu.prefab"), files.Find(guid));
        Assert.Null(files.Find("11111111111111111111111111111111"));         // Unity такие папки не читает
    }

    [Fact]
    public void Hex_escape_is_a_letter()
    {
        var text = UnityYaml.Documents("--- !u!114 &1\nMonoBehaviour:\n  m_text: \"\\xA9 {company} | {ver}\"\n")["1"].Body;
        Assert.Equal("© {company} | {ver}", UnityYaml.Text(text["m_text"]));
    }

    [Fact]
    public void Object_added_in_a_variant_takes_its_place_among_children()
    {
        const string baseGuid = "150de9fc7735f89449db19aa9e4db53c";
        Put("Assets/Base.prefab", """
            --- !u!1 &10
            GameObject:
              m_Name: Buttons
            --- !u!224 &11
            RectTransform:
              m_GameObject: {fileID: 10}
              m_Father: {fileID: 0}
              m_Children:
              - {fileID: 21}
              - {fileID: 31}
            --- !u!1 &20
            GameObject:
              m_Name: Start
            --- !u!224 &21
            RectTransform:
              m_GameObject: {fileID: 20}
              m_Father: {fileID: 11}
              m_Children: []
            --- !u!1 &30
            GameObject:
              m_Name: Quit
            --- !u!224 &31
            RectTransform:
              m_GameObject: {fileID: 30}
              m_Father: {fileID: 11}
              m_Children: []
            """, baseGuid);
        Put("Assets/Variant.prefab", $$"""
            --- !u!1001 &500
            PrefabInstance:
              m_Modification:
                m_TransformParent: {fileID: 0}
                m_Modifications: []
                m_AddedGameObjects:
                - targetCorrespondingSourceObject: {fileID: 11, guid: {{baseGuid}}, type: 3}
                  insertIndex: 1
                  addedObject: {fileID: 41}
              m_SourcePrefab: {fileID: 100100000, guid: {{baseGuid}}, type: 3}
            --- !u!224 &600 stripped
            RectTransform:
              m_CorrespondingSourceObject: {fileID: 11, guid: {{baseGuid}}, type: 3}
              m_PrefabInstance: {fileID: 500}
            --- !u!1 &40
            GameObject:
              m_Name: Settings
            --- !u!224 &41
            RectTransform:
              m_GameObject: {fileID: 40}
              m_Father: {fileID: 600}
              m_Children: []
            """, "22222222222222222222222222222222");
        var files = UnityFiles.Of(Path.Combine(root, "Assets"));
        var nodes = new UnityGraph(files.Find).Load(Path.Combine(root, "Assets/Variant.prefab"), "22222222222222222222222222222222");
        var buttons = nodes.Values.Single(node => node.Kind == UnityGraph.Rect && UnityGraph.Ref(node.Data["m_Father"]) == 0);
        var names = buttons.Data["m_Children"]!.AsArray()
            .Select(child => nodes[UnityGraph.Ref(child)])
            .Select(place => UnityYaml.Text(nodes[UnityGraph.Ref(place.Data["m_GameObject"])].Data["m_Name"]))
            .ToList();
        Assert.Equal(["Start", "Settings", "Quit"], names);
    }
}
