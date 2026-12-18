using System.Text.Json.Nodes;
using PG.Import;
using PG.Import.Unity;
using Xunit;

namespace PG.Import.Tests;

/// <summary>
/// Её меню и настройки из World without Time (пакет com.pg.menu, 18.12): выпадающие списки, полосы прокрутки,
/// EventTrigger, Selectable и вызовы её скриптов переносятся во встроенное движка, без потерь.
/// </summary>
public class MenuImportTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("pg-menu-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    /// <summary>Скрипт с этим номером (guid) — файл с этим именем: так импорт узнаёт класс.</summary>
    private void Script(string assets, string name, string guid)
    {
        var folder = Path.Combine(assets, "Scripts");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name + ".cs"), "");
        File.WriteAllText(Path.Combine(folder, name + ".cs.meta"), $"fileFormatVersion: 2\nguid: {guid}\n");
    }

    private static string Object(long id, string name, long rect, long father) => """
        --- !u!1 &@ID@
        GameObject:
          m_Name: @NAME@
          m_IsActive: 1
        --- !u!224 &@RECT@
        RectTransform:
          m_GameObject: {fileID: @ID@}
          m_LocalPosition: {x: 0, y: 0, z: 0}
          m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
          m_LocalScale: {x: 1, y: 1, z: 1}
          m_Father: {fileID: @FATHER@}
          m_AnchorMin: {x: 0, y: 0}
          m_AnchorMax: {x: 1, y: 1}
          m_AnchoredPosition: {x: 0, y: 0}
          m_SizeDelta: {x: 0, y: 0}
          m_Pivot: {x: 0.5, y: 0.5}

        """.Replace("@FATHER@", father.ToString()).Replace("@RECT@", rect.ToString()).Replace("@NAME@", name).Replace("@ID@", id.ToString());

    private static string Behaviour(long id, long owner, string guid, string body) =>
        $"--- !u!114 &{id}\nMonoBehaviour:\n  m_GameObject: {{fileID: {owner}}}\n  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}\n{body}\n";

    private static string Call(long target, string type, string method, int mode = 1, int indent = 6) =>
        string.Join("\n", new[]
        {
            $"- m_Target: {{fileID: {target}}}",
            $"  m_TargetAssemblyTypeName: {type}, Assembly-CSharp",
            $"  m_MethodName: {method}",
            $"  m_Mode: {mode}",
            "  m_Arguments:",
            "    m_StringArgument: ",
        }.Select(line => new string(' ', indent) + line)) + "\n";

    [Fact]
    public void Menu_parts_and_her_script_calls_become_engine_ones()
    {
        var assets = Path.Combine(root, "Unity", "Assets");
        Directory.CreateDirectory(assets);
        Script(assets, "TMP_Dropdown", "d1");
        Script(assets, "Scrollbar", "d2");
        Script(assets, "ScrollRect", "d3");
        Script(assets, "EventTrigger", "d4");
        Script(assets, "Selectable", "d5");
        Script(assets, "Button", "d6");
        Script(assets, "Slider", "d7");
        Script(assets, "CursorVisibleMenuChanger", "d8");
        var prefab = Path.Combine(assets, "Menu.prefab");
        File.WriteAllText(prefab, "%YAML 1.1\n" + Object(1, "Menu", 2, 0) + Object(10, "Language", 11, 2) + Object(20, "List", 21, 2)
            + Object(30, "Bar", 31, 2) + Object(32, "Handle", 33, 31) + Object(40, "Tab", 41, 2) + Object(50, "Quit", 51, 2) + Object(60, "Volume", 61, 2)
            + Behaviour(3, 1, "d8", "")
            + Behaviour(12, 10, "d1", """
              m_Interactable: 1
              m_Value: 0
              m_Options:
                m_Options:
                - m_Text: Option A
              m_OnValueChanged:
                m_PersistentCalls:
                  m_Calls:
            """ + "\n" + Call(0, "PG.LocalizationManagement.LocalizationChanger", "OnLanguageChange", 0))
            + Behaviour(22, 20, "d3", "  m_VerticalScrollbar: {fileID: 34}\n  m_HorizontalScrollbar: {fileID: 0}")
            + Behaviour(34, 30, "d2", "  m_HandleRect: {fileID: 33}\n  m_Direction: 2\n  m_Value: 1\n  m_Size: 0.4\n  m_Interactable: 1")
            + Behaviour(42, 40, "d5", "  m_Interactable: 1")
            + Behaviour(43, 40, "d4", """
              m_Delegates:
              - eventID: 16
                callback:
                  m_PersistentCalls:
                    m_Calls:
            """ + "\n" + Call(52, "UnityEngine.UI.Selectable", "Select", indent: 8))
            + Behaviour(52, 50, "d6", """
              m_Interactable: 1
              m_OnClick:
                m_PersistentCalls:
                  m_Calls:
            """ + "\n" + Call(0, "Menu", "OnQuit"))
            + Behaviour(62, 60, "d7", """
              m_MinValue: -60
              m_MaxValue: 0
              m_OnValueChanged:
                m_PersistentCalls:
                  m_Calls:
            """ + "\n" + Call(0, "AudioSettings", "OnMusicSoundChange", 0)));
        var setup = new ImportSetup(UnityFiles.Of(assets), Path.Combine(root, "Game"), new ComponentSchema(new JsonObject()), new FieldDefaults([]));
        var (items, lost) = new SceneConverter(prefab, setup).Run();
        var byName = items.ToDictionary(p => (string)p.Value!["name"]!, p => (Id: p.Key, Parts: p.Value!["components"]!.AsObject()));

        Assert.Empty(lost);
        Assert.True(byName["Menu"].Parts.ContainsKey("MenuCursor"));
        var language = byName["Language"].Parts;
        Assert.True(language.ContainsKey("LanguageList"));                    // её список языков — встроенный список движка
        Assert.Empty(language["Dropdown"]!["OnChange"]!.AsArray());

        Assert.Equal(byName["Bar"].Id, (string?)byName["List"].Parts["ScrollRect"]!["VerticalBar"]);
        var bar = byName["Bar"].Parts["Scrollbar"]!;
        Assert.Equal(byName["Handle"].Id, (string?)bar["Handle"]);
        Assert.Equal("BottomToTop", (string?)bar["Direction"]);
        Assert.Equal(.4, (double)bar["Size"]!, 3);

        var tab = byName["Tab"].Parts;
        Assert.True(tab.ContainsKey("Button"));                              // Selectable — кнопка без нажатия
        var cancel = tab["EventTrigger"]!["OnCancel"]!.AsArray().Single()!;
        Assert.Equal("Object.Select", (string?)cancel["call"]);
        Assert.Equal(byName["Quit"].Id, (string?)cancel["object"]);          // ссылка на компонент Button — на его объект

        var quit = byName["Quit"].Parts["Button"]!["OnClick"]!.AsArray().Single()!;
        Assert.Equal("Object.Quit", (string?)quit["call"]);
        Assert.Equal(byName["Quit"].Id, (string?)quit["object"]);            // цели в префабе нет — сама кнопка

        var volume = byName["Volume"].Parts["Slider"]!["OnChange"]!.AsArray().Single()!;
        Assert.Equal("Settings.MusicVolumeDecibels", (string?)volume["call"]);
        Assert.Equal(byName["Volume"].Id, (string?)volume["object"]);
    }
}
