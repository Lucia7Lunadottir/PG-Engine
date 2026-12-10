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
    from pg_editor.core import unity_prefab
    plain = tmp_path / "a.prefab"
    plain.write_text("%YAML 1.1\n--- !u!1 &1\nGameObject:\n  m_Name: a\n")
    assert not unity_prefab.has_particles(plain)
    plain.write_text("%YAML 1.1\n--- !u!198 &2\nParticleSystem:\n  lengthInSec: 1\n")
    assert unity_prefab.has_particles(plain)
