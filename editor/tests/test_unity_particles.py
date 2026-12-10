"""Частицы из Unity: префаб -> наш префаб."""
import json

import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QImage, QVector3D

from pg_editor.core.assets import prefab_files
from pg_editor.core.unity import unity_particles as up, unity_prefab, unity_yaml
from test_play import errors, game                               # noqa: F401

NUMBER = "{name}:\n{pad}  serializedVersion: 2\n{pad}  minMaxState: {state}\n{pad}  scalar: {high}\n{pad}  minScalar: {low}\n"


def value(name, high, low=None, pad="    "):
    return pad + NUMBER.format(name=name, pad=pad, state=0 if low is None else 3, high=high, low=low or 0)


def fire(extra="", shape="4", renderer="0"):
    """Префаб: корень Fire, у него источник, ребёнок Sparks с источником; Sparks срабатывает, когда частица Fire исчезла."""
    def system(own, go, more):
        return f"""--- !u!198 &{own}
ParticleSystem:
  m_GameObject: {{fileID: {go}}}
  lengthInSec: 3
  looping: 0
  playOnAwake: 1
  moveWithTransform: 1
  scalingMode: 1
  InitialModule:
    enabled: 1
{value("startLifetime", 4, 1)}{value("startSpeed", 6)}{value("startSize", .5)}    startColor:
      minMaxState: 0
      maxColor: {{r: 1, g: 0.5, b: 0, a: 1}}
{value("gravityModifier", 2)}    maxNumParticles: 77
  ShapeModule:
    enabled: 1
    type: {shape}
    angle: 30
    m_Position: {{x: 0, y: 0, z: 0}}
    m_Rotation: {{x: 0, y: 0, z: 0}}
    m_Scale: {{x: 1, y: 1, z: 1}}
    radius:
      value: 2
  EmissionModule:
    enabled: 1
{value("rateOverTime", 12)}  SizeModule:
    enabled: 1
    curve:
      minMaxState: 1
      scalar: 2
      maxCurve:
        m_Curve:
        - serializedVersion: 3
          time: 0
          value: 1
        - serializedVersion: 3
          time: 1
          value: 0.25
{more}--- !u!199 &{own}9
ParticleSystemRenderer:
  m_GameObject: {{fileID: {go}}}
  m_Enabled: 1
  m_Materials:
  - {{fileID: 2100000, guid: aaaa, type: 2}}
  m_RenderMode: {renderer}
"""
    sub = """  SubModule:
    enabled: 1
    subEmitters:
    - serializedVersion: 3
      emitter: {fileID: 60}
      type: 2
"""
    return "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n" + f"""--- !u!1 &10
GameObject:
  m_Name: "Fire \\u2013 One"
  m_IsActive: 1
--- !u!4 &20
Transform:
  m_GameObject: {{fileID: 10}}
  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}
  m_LocalPosition: {{x: 500, y: 2, z: 3}}
  m_LocalScale: {{x: 2, y: 2, z: 2}}
  m_Father: {{fileID: 0}}
--- !u!1 &30
GameObject:
  m_Name: Sparks
  m_IsActive: 1
--- !u!4 &40
Transform:
  m_GameObject: {{fileID: 30}}
  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}
  m_LocalPosition: {{x: 1, y: 2, z: 3}}
  m_LocalScale: {{x: 1, y: 1, z: 1}}
  m_Father: {{fileID: 20}}
""" + system(50, 10, sub + extra) + system(60, 30, "")


@pytest.fixture
def unity(tmp_path):
    """Проект Unity рядом с нашим."""
    assets = tmp_path / "UnityGame/Assets/Prefabs"
    assets.mkdir(parents=True)
    (assets / "Fire.prefab").write_text(fire())
    (assets / "Glow.mat").write_text("%YAML 1.1\n--- !u!21 &2100000\nMaterial:\n  m_Name: Glow\n  m_SavedProperties:\n    m_TexEnvs:\n    - _MainTex:\n        m_Texture: {fileID: 2800000, guid: bbbb, type: 3}\n"
                                     "    m_Floats:\n    - _DstBlend: 10\n    m_Colors:\n    - _BaseColor: {r: 4, g: 4, b: 4, a: 1}\n")
    (assets / "Glow.mat.meta").write_text("fileFormatVersion: 2\nguid: aaaa\n")
    picture = QImage(8, 8, QImage.Format.Format_RGB32)
    picture.fill(QColor("black"))
    picture.setPixelColor(4, 4, QColor("#804000"))
    picture.save(str(assets / "smoke.jpg".replace("jpg", "png")))
    (assets / "smoke.png.meta").write_text("fileFormatVersion: 2\nguid: bbbb\n")
    return assets / "Fire.prefab"


def converted(path, project):
    content, lost = unity_prefab.convert(path, project)
    content = prefab_files.parse(json.dumps({"format": 1, **content}))
    return content, {i["name"]: i for i in content["items"].values()}, lost


def test_tree_and_numbers(unity, tmp_path):
    content, names, lost = converted(unity, tmp_path)
    root = content["items"][content["root"]]
    assert root["name"] == "Fire – One" and root["components"]["Transform"]["Position"] == [0, 0, 0] and root["components"]["Transform"]["Scale"] == [2, 2, 2]
    sparks = names["Sparks"]
    assert sparks["parent"] == content["root"] and sparks["components"]["Transform"]["Position"] == [1, 2, -3]       # ось Z смотрит в другую сторону
    own = names["Particles"]["components"]["ParticleSystem"]    # у Fire есть ребёнок: источник — отдельным объектом
    assert names["Particles"]["parent"] == content["root"] and content["items"][own["OnDeath"]] is sparks
    assert (own["Lifetime"], own["LifetimeSpread"], own["Speed"], own["Rate"], own["MaxParticles"], own["Loop"], own["Space"]) == (4, .75, 6, 12, 77, False, "World")
    assert own["Gravity"] == pytest.approx(19.62) and own["SizeOverLife"] == [[0, 2], [1, .5]] and (own["Shape"], own["Radius"], own["Angle"]) == ("Cone", 2, 30)
    assert own["StartSize"] == 1.0 and sparks["components"]["ParticleSystem"]["StartSize"] == .5                     # Unity увеличивала вместе с объектом
    assert own["Colors"][0][1] == "#ffbc00"[:3] + own["Colors"][0][1][3:] and own["Glow"] == pytest.approx(4, abs=.1) and not lost


def test_jet_flies_along_unity_z(unity, tmp_path):
    from pg_editor.core import transforms as tf
    content, names, _lost = converted(unity, tmp_path)
    item = next(i for i, v in content["items"].items() if v["name"] == "Sparks")
    way = tf.world_matrix(content["items"], item).mapVector(QVector3D(0, 1, 0)).normalized()       # наша струя летит вдоль Y
    assert (way - QVector3D(0, 0, -1)).length() < 1e-4


def test_black_picture_is_cut_out(unity, tmp_path):
    _content, names, _lost = converted(unity, tmp_path)
    own = names["Sparks"]["components"]["ParticleSystem"]
    assert own["Blend"] == "Transparent" and own["Texture"] == "Textures/Particles/smoke cut.png"
    image = QImage(str(tmp_path / own["Texture"]))
    assert image.pixelColor(0, 0).alpha() == 0 and image.pixelColor(4, 4).alpha() == 0x80 and image.pixelColor(4, 4).red() == 255


@pytest.mark.parametrize("text", ["", "junk", "--- !u!1 &1\nGameObject:\n  m_Name: A\n", fire()[:700], fire().replace("m_Father: {fileID: 20}", "m_Father: {fileID: 40}")])
def test_odd_files(tmp_path, text):
    path = tmp_path / "x.prefab"
    path.write_text(text)
    try:
        content, _names, _lost = converted(path, tmp_path)
    except ValueError:
        return
    assert content["items"]


def test_lost_is_named(tmp_path):
    path = tmp_path / "x.prefab"
    path.write_text(fire(extra="  TriggerModule:\n    enabled: 1\n", shape="6", renderer="4"))
    assert converted(path, tmp_path)[2] == {"triggers", "mesh shape", "mesh particles"}


def test_yaml_lists_and_links():
    raw = unity_yaml.parse("  a: 1\n  b:\n  - {fileID: 5, guid: x}\n  - {fileID: 6}\n  c:\n  - d: 1\n    e:\n      f: 2\n  - d: 3\n  g: []\n  h: text: with colon\n")
    assert raw["b"] == [{"fileID": "5", "guid": "x"}, {"fileID": "6"}] and raw["c"] == [{"d": "1", "e": {"f": "2"}}, {"d": "3"}] and raw["g"] == [] and raw["a"] == "1"
    assert unity_yaml.link(raw["b"][0]) == ("5", "x") and unity_yaml.number("oops", 3) == 3


def test_color_keeps_brightness_apart():
    gradient, glow = up.colors(([(0.0, [1, 1, 1])], [(0.0, 1.0)]), None, (8.0, 4.0, 0.0, 1.0))
    assert glow == 8 and gradient[0][1].startswith("#ff") and gradient[0][1].endswith("00")


def test_folder_dropped_into_project(game, unity, tmp_path):     # noqa: F811
    win, home = game, tmp_path / "Prefabs"
    home.mkdir(exist_ok=True)
    win.assets.bring_all([str(unity.parent)], str(home))
    made = home / "Fire.pgprefab"
    assert made.exists() and not errors(win)
    made.write_text(made.read_text().replace("Sparks", "Mine"))
    win.assets.bring_all([str(unity)], str(home))               # правки человека не затираются
    assert "Mine" in made.read_text()
    count = len(win.doc.data["scene"])
    win.assets.drop(str(unity), QVector3D(0, 0, 0), QPointF())
    assert len(win.doc.data["scene"]) == count + 3
