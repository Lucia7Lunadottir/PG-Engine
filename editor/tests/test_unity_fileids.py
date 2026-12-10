"""Номера частей FBX, как их считает Unity (её деревья WWT 10.12): материалы листвы и ствола префаб назначает по ним."""
import json
import struct

from pg_editor.core.unity.unity_fileids import file_id, renderers, xxh64


def _glb(path, nodes, tops):
    """.glb только с узлами: для имён и иерархии больше ничего не нужно."""
    text = json.dumps({"asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": tops}], "nodes": nodes}).encode()
    text += b" " * (-len(text) % 4)
    path.write_bytes(b"glTF" + struct.pack("<II", 2, 12 + 8 + len(text)) + struct.pack("<I", len(text)) + b"JSON" + text)
    return path


def test_hash_and_her_real_numbers():
    assert xxh64(b"") == 0xEF46DB3751D8E999
    assert file_id("GameObject", "//RootNode/root") == 919132149155446097          # корень любой модели
    assert file_id("Transform", "//RootNode/root/Transform") == -8679921383154817045


def test_renderers_of_her_pine_tree(tmp_path):
    """Pine_Tree_2.fbx: номера из её префаба Pine_Tree_2A — три уровня хвои и ствол."""
    names = ["Pine_Needles_LOD0", "Pine_Needles_LOD1", "Pine_Needles_LOD2", "Trunk_Pine"]
    found = renderers(_glb(tmp_path / "pine.glb", [{"name": n} for n in names], [0, 1, 2, 3]))
    assert found[-490551697374693166] == "Trunk_Pine"
    assert found[-6593642932665082029] == "Pine_Needles_LOD0"
    assert found[-1548119736888028130] == "Pine_Needles_LOD1"
    assert found[-3972697369547391303] == "Pine_Needles_LOD2"


def test_single_top_node_is_the_root(tmp_path):
    """Один верхний узел сливается с корнем модели: его дети — прямо под «root»."""
    nodes = [{"name": "Pine_Tree_2", "children": [1]}, {"name": "Trunk_Pine"}]
    assert renderers(_glb(tmp_path / "one.glb", nodes, [0]))[-490551697374693166] == "Trunk_Pine"
