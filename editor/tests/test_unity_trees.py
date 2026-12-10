"""Деревья World without Time (её 10.12): префаб-модель переносится с материалами частей, своими LOD и капсулой ствола."""
import json
from pathlib import Path
import shutil

import pytest

from pg_editor.app import unity

PINE = Path("/mnt/Main/Git Projects/World-without-Time/World without Time/Assets/Plugins/CartoonStyleFantasyEnvironment/Prefabs/Trees/Pine_Tree_2A.prefab")
needs = pytest.mark.skipif(not PINE.exists() or not shutil.which("blender"), reason="нет WWT или Blender")


@needs
def test_pine_prefab_keeps_part_materials_and_trunk_collider(tmp_path):
    target = unity.bring(tmp_path, PINE)
    prefab = json.loads(target.read_text())
    root = prefab["items"][prefab["root"]]["components"]
    materials = root["MeshRenderer"]["Materials"]
    assert materials["Pine_Needles"].endswith("Leaf_Pine_A.pgmat") and materials["Trunk_Pine"].endswith("Trunk.pgmat")
    leaf = json.loads((tmp_path / materials["Pine_Needles"]).read_text())
    assert (leaf["Blend"], leaf["Cutoff"]) == ("Cutout", .25)                         # Shader Graph листвы: своя вырезка
    collider = root["Collider"]
    assert (collider["Shape"], collider["Fit"]) == ("Capsule", "Custom")
    assert collider["Size"] == pytest.approx([1, 10.450379, 1]) and collider["Center"] == pytest.approx([0, 4.7251897, 0])


def test_particle_prefabs_still_go_the_particle_way(tmp_path):
    from pg_editor.core.unity import unity_prefab
    plain = tmp_path / "a.prefab"
    plain.write_text("%YAML 1.1\n--- !u!1 &1\nGameObject:\n  m_Name: a\n")
    assert not unity_prefab.has_particles(plain)
    plain.write_text("%YAML 1.1\n--- !u!198 &2\nParticleSystem:\n  lengthInSec: 1\n")
    assert unity_prefab.has_particles(plain)


GRASS = PINE.parents[1] / "Grasses/Grass_2C.prefab"


@needs
def test_grass_graph_cuts_holes_and_shows_both_sides(tmp_path):
    """Трава WWT: вырезка включена в настройках графа (Alpha Clip, порог 0.5 в узле), обе стороны — Render Face Both."""
    prefab = json.loads(unity.bring(tmp_path, GRASS).read_text())
    renderer = next(e["components"]["MeshRenderer"] for e in prefab["items"].values() if e["components"].get("MeshRenderer", {}).get("Model"))
    grass = json.loads((tmp_path / renderer["Material"]).read_text())
    assert (grass["Blend"], grass["Cutoff"], grass["TwoSided"], grass["Roughness"]) == ("Cutout", .5, True, 1)


def test_graph_settings_are_read(tmp_path):
    from pg_editor.core.unity.unity_shadergraph import UnityShaderGraph
    graph = tmp_path / "G.shadergraph"
    parts = [{"m_ObjectId": "t", "m_AlphaClip": True, "m_RenderFace": 0, "m_SurfaceType": 0},
             {"m_ObjectId": "b1", "m_Name": "SurfaceDescription.AlphaClipThreshold", "m_Slots": [{"m_Id": "s1"}]}, {"m_ObjectId": "s1", "m_Value": 0.3},
             {"m_ObjectId": "b2", "m_Name": "SurfaceDescription.Smoothness", "m_Slots": [{"m_Id": "s2"}]}, {"m_ObjectId": "s2", "m_Value": 0.0},
             {"m_ObjectId": "p", "m_DefaultReferenceName": "_MainColor"}]
    graph.write_text("\n\n".join(json.dumps(part, indent=4) for part in parts))     # как пишет Unity: объекты через пустую строку
    read = UnityShaderGraph.read(graph)
    assert (read.alpha_clip, read.threshold, read.two_sided, read.transparent) == (True, .3, True, False)
    assert read.properties == {"_MainColor"}
    assert read.roughness({"_Smoothness": .5}, lambda v, usual=0: usual if v is None else v) == 1      # .mat врёт, граф матовый
    graph.write_text(json.dumps({"m_ObjectId": "t", "m_AlphaClip": False, "m_RenderFace": 2, "m_SurfaceType": 1}, indent=4))
    read = UnityShaderGraph.read(graph)
    assert (read.alpha_clip, read.two_sided, read.transparent) == (False, False, True)
    assert UnityShaderGraph.read(tmp_path / "Lit.shader") is None
