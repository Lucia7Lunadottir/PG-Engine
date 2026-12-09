"""Сцена Unity -> наша (core/unity_scene.py): вложенные префабы с правками, заглушки, перенесённые строки YAML."""
from pg_editor.core import unity_scene
from pg_editor.core.unity_files import UnityFiles
from pg_editor.core.unity_yaml import parse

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
