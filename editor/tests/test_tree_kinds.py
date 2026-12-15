"""Её 16.12: у Trees несколько видов деревьев (модель или префаб); кисть сажает их по весу. Старый лес читается как первый вид."""
import base64
import random
import zlib

import numpy as np

from pg_editor.core import migrations
from pg_editor.core.land import trees


def test_old_places_read_as_first_kind():
    old = base64.b64encode(zlib.compress(np.array([[1, 2, 3, 4]], "<f4").tobytes())).decode()
    places = trees.places_of(old)
    assert places.shape == (1, 5) and places[0, 4] == 0


def test_brush_plants_every_kind_by_weight():
    values = {"Places": "", "MinScale": 1, "MaxScale": 1, "Kinds": [{"Model": "a.glb", "Weight": 1}, {"Model": "b.glb", "Weight": 3}]}
    planted = trees.planted(values, 0, 0, 50, .5, 200, random.Random(1))
    assert planted["Places"].startswith(trees.VERSION)
    kinds = trees.places_of(planted["Places"])[:, 4]
    assert set(kinds) == {0, 1} and (kinds == 1).sum() > (kinds == 0).sum() * 2


def test_old_forest_model_becomes_first_kind():
    new = migrations.upgrade("Trees", {"Model": "Oak.glb", "Material": "Leaf.pgmat"})
    assert new["Kinds"] == [{"Model": "Oak.glb", "Material": "Leaf.pgmat", "Materials": {}, "Weight": 1.0}]
    assert migrations.upgrade("Trees", new) is new


def test_prefab_row_of_the_first_day_moves_into_model():
    new = migrations.upgrade("Trees", {"Kinds": [{"Model": "", "Prefab": "Pine.pgprefab", "Weight": 2}]})
    assert new["Kinds"] == [{"Model": "Pine.pgprefab", "Weight": 2}]


def test_material_parts_come_from_the_kind_row_and_its_prefab():
    from pg_editor.core.assets import mesh_materials

    class Doc:
        data = {"scene": {"f": {"components": {"Trees": {"Kinds": [
            {"Model": "Oak.glb"}, {"Model": "Pine.pgprefab", "Materials": {"#1": "Mine.pgmat"}}]}}}},
            "prefabs": {"Pine.pgprefab": {"root": "r", "items": {"r": {"components": {"MeshRenderer": {"Model": "Pine.glb", "Materials": {"#0": "Bark.pgmat"}}}}}}}}
    assert mesh_materials.mesh_of(Doc, None, "f", "Trees", "Kinds", 0)["Model"] == "Oak.glb"
    pine = mesh_materials.mesh_of(Doc, None, "f", "Trees", "Kinds", 1)
    assert pine["Model"] == "Pine.glb" and pine["Materials"] == {"#0": "Bark.pgmat", "#1": "Mine.pgmat"}
