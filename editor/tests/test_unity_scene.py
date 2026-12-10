"""Сцена Unity -> наша (core/unity_scene.py): вложенные префабы с правками, заглушки, перенесённые строки YAML."""
from pg_editor.core.unity import unity_scene
from pg_editor.core.unity.unity_files import UnityFiles
from pg_editor.core.unity.unity_yaml import parse

HEAD = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n"
LAMP = HEAD + """--- !u!1 &100
GameObject:
  m_Component:
  - component: {fileID: 200}
  - component: {fileID: 300}
  m_Name: Lamp
  m_IsActive: 1
--- !u!4 &200
Transform:
  m_GameObject: {fileID: 100}
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalPosition: {x: 0, y: 0, z: 0}
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_Children: []
  m_Father: {fileID: 0}
--- !u!108 &300
Light:
  m_GameObject: {fileID: 100}
  m_Type: 2
  m_Color: {r: 1, g: 0.5, b: 0, a: 1}
  m_Intensity: 1
  m_Range: 10
"""
SCENE = HEAD + """--- !u!1 &10
GameObject:
  m_Component:
  - component: {fileID: 11}
  m_Name: Room
  m_IsActive: 1
--- !u!4 &11
Transform:
  m_GameObject: {fileID: 10}
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalPosition: {x: 0, y: 0, z: 0}
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_Children:
  - {fileID: 51}
  m_Father: {fileID: 0}
--- !u!1001 &50
PrefabInstance:
  m_Modification:
    m_TransformParent: {fileID: 11}
    m_Modifications:
    - target: {fileID: 100, guid: aaaa1111aaaa1111aaaa1111aaaa1111,
        type: 3}
      propertyPath: m_Name
      value: Big Lamp
      objectReference: {fileID: 0}
    - target: {fileID: 200, guid: aaaa1111aaaa1111aaaa1111aaaa1111, type: 3}
      propertyPath: m_LocalPosition.z
      value: 3
      objectReference: {fileID: 0}
    - target: {fileID: 300, guid: aaaa1111aaaa1111aaaa1111aaaa1111, type: 3}
      propertyPath: m_Intensity
      value: 7
      objectReference: {fileID: 0}
    m_RemovedComponents: []
  m_SourcePrefab: {fileID: 100100000, guid: aaaa1111aaaa1111aaaa1111aaaa1111, type: 3}
--- !u!4 &51 stripped
Transform:
  m_CorrespondingSourceObject: {fileID: 200, guid: aaaa1111aaaa1111aaaa1111aaaa1111, type: 3}
  m_PrefabInstance: {fileID: 50}
--- !u!1 &60
GameObject:
  m_Component:
  - component: {fileID: 61}
  m_Name: Shade
  m_IsActive: 0
--- !u!4 &61
Transform:
  m_GameObject: {fileID: 60}
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalPosition: {x: 1, y: 2, z: 5}
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_Children: []
  m_Father: {fileID: 51}
"""


def project(tmp_path):
    assets = tmp_path / "Unity" / "Assets"
    assets.mkdir(parents=True)
    (assets / "Lamp.prefab").write_text(LAMP)
    (assets / "Lamp.prefab.meta").write_text("fileFormatVersion: 2\nguid: aaaa1111aaaa1111aaaa1111aaaa1111\n")
    (assets / "Room.unity").write_text(SCENE)
    return assets


def test_prefab_instance_with_changes_and_a_child_on_it(tmp_path):
    assets = project(tmp_path)
    items, lost = unity_scene.convert(assets / "Room.unity", UnityFiles(assets), tmp_path / "Ours")
    by_name = {e["name"]: (i, e) for i, e in items.items()}
    assert set(by_name) == {"Room", "Big Lamp", "Shade"}, by_name.keys()          # правка имени дошла
    room, lamp, shade = (by_name[n] for n in ("Room", "Big Lamp", "Shade"))
    assert lamp[1]["parent"] == room[0] and shade[1]["parent"] == lamp[0]       # ребёнок прицеплен к заглушке вставки
    assert lamp[1]["components"]["Transform"]["Position"] == [0.0, 0.0, -3.0]   # ось Z Unity отражена
    light = lamp[1]["components"]["Light"]
    assert light["Intensity"] == 7 and light["Type"] == "Point" and light["Color"] == "#ff8000"
    assert shade[1]["active"] is False
    assert not lost


def test_wrapped_yaml_lines_and_escapes():
    raw = parse('a: {fileID: 1, guid: b,\n    type: 3}\nt: "\\u041C\\u0438\n  \\u0440\\n2"\nn: 5\n')
    assert raw == {"a": {"fileID": "1", "guid": "b", "type": "3"}, "t": "Ми р\n2", "n": "5"}


UI = HEAD + """--- !u!1 &10
GameObject:
  m_Component:
  - component: {fileID: 11}
  - component: {fileID: 12}
  - component: {fileID: 13}
  m_Name: Menu
  m_IsActive: 1
--- !u!224 &11
RectTransform:
  m_GameObject: {fileID: 10}
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_Children:
  - {fileID: 21}
  m_Father: {fileID: 0}
  m_AnchorMin: {x: 0, y: 0}
  m_AnchorMax: {x: 0, y: 0}
  m_AnchoredPosition: {x: 0, y: 0}
  m_SizeDelta: {x: 0, y: 0}
  m_Pivot: {x: 0, y: 0}
--- !u!223 &12
Canvas:
  m_GameObject: {fileID: 10}
  m_RenderMode: 0
  m_SortingOrder: 3
--- !u!114 &13
MonoBehaviour:
  m_GameObject: {fileID: 10}
  m_Script: {fileID: 11500000, guid: cccc0000cccc0000cccc0000cccc0001, type: 3}
  m_ReferenceResolution: {x: 1280, y: 720}
  m_MatchWidthOrHeight: 1
--- !u!1 &20
GameObject:
  m_Component:
  - component: {fileID: 21}
  - component: {fileID: 22}
  - component: {fileID: 23}
  m_Name: Play
  m_IsActive: 1
--- !u!224 &21
RectTransform:
  m_GameObject: {fileID: 20}
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_Children: []
  m_Father: {fileID: 11}
  m_AnchorMin: {x: 0, y: 1}
  m_AnchorMax: {x: 0, y: 1}
  m_AnchoredPosition: {x: 120, y: -80}
  m_SizeDelta: {x: 200, y: 50}
  m_Pivot: {x: 0, y: 1}
--- !u!114 &22
MonoBehaviour:
  m_GameObject: {fileID: 20}
  m_Script: {fileID: 11500000, guid: cccc0000cccc0000cccc0000cccc0002, type: 3}
  m_Color: {r: 0, g: 0, b: 1, a: 0.5}
  m_Sprite: {fileID: 10905, guid: 0000000000000000f000000000000000, type: 0}
  m_Type: 1
--- !u!114 &23
MonoBehaviour:
  m_GameObject: {fileID: 20}
  m_Script: {fileID: 11500000, guid: cccc0000cccc0000cccc0000cccc0003, type: 3}
  m_Interactable: 1
  m_Colors:
    m_HighlightedColor: {r: 1, g: 0, b: 0, a: 1}
    m_PressedColor: {r: 0, g: 1, b: 0, a: 1}
    m_DisabledColor: {r: 0.5, g: 0.5, b: 0.5, a: 1}
    m_FadeDuration: 0.2
  m_OnClick:
    m_PersistentCalls:
      m_Calls:
      - m_Target: {fileID: 10}
        m_TargetAssemblyTypeName: PG.MenuManagement.Menu, PG.Menu
        m_MethodName: StartGame
        m_Mode: 1
        m_Arguments:
          m_IntArgument: 0
"""


def test_canvas_with_a_button(tmp_path):
    assets = tmp_path / "Unity" / "Assets"
    assets.mkdir(parents=True)
    for n, name in enumerate(("CanvasScaler", "Image", "Button"), 1):
        (assets / f"{name}.cs").write_text("")
        (assets / f"{name}.cs.meta").write_text(f"guid: cccc0000cccc0000cccc0000cccc000{n}\n")
    (assets / "Menu.unity").write_text(UI)
    ours = tmp_path / "Ours"
    items, lost = unity_scene.convert(assets / "Menu.unity", UnityFiles(assets), ours)
    by_name = {e["name"]: (i, e) for i, e in items.items()}
    menu, play = by_name["Menu"][1]["components"], by_name["Play"][1]["components"]
    assert menu["Canvas"]["Reference"] == [1280.0, 720.0] and menu["Canvas"]["Match"] == 1 and menu["Canvas"]["Order"] == 3
    rect = play["RectTransform"]
    assert rect["Position"] == [120.0, -80.0] and rect["Size"] == [200.0, 50.0] and rect["AnchorMin"] == [0.0, 1.0] and rect["Pivot"] == [0.0, 1.0]
    image = play["Image"]
    assert image["Color"] == "#0000ff" and image["Alpha"] == .5 and image["Radius"] == 4 and image["Sprite"] == ""     # встроенный UISprite — скругление
    button = play["Button"]
    assert button["HoverColor"] == "#ff0000" and button["FadeTime"] == .2
    assert button["OnClick"] == [{"object": by_name["Menu"][0], "call": "Menu.StartGame", "value": None}]
    assert not lost
