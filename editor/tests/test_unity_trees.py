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


GRASS = PINE.parents[1] / "Grasses/Grass_2C.prefab"


@needs
def test_grass_graph_cuts_holes_and_shows_both_sides(tmp_path):
    """Трава WWT: вырезка включена в настройках графа (Alpha Clip, порог 0.5 в узле), обе стороны — Render Face Both."""
    prefab = json.loads(unity.bring(tmp_path, GRASS).read_text())
    renderer = next(item["components"]["MeshRenderer"] for item in prefab["items"].values() if item["components"].get("MeshRenderer", {}).get("Model"))
    grass = json.loads((tmp_path / renderer["Material"]).read_text())
    assert (grass["Blend"], grass["Cutoff"], grass["TwoSided"], grass["Roughness"]) == ("Cutout", .5, True, 1)
