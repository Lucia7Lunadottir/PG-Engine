"""Её 16.12: «префабы редактировать нельзя». Двойной щелчок открывает префаб одного (как Prefab Mode в Unity): его
части в «Иерархии», над ними «‹ Имя» (C#: Hierarchy/PrefabHeader.cs), правки — в файл по Ctrl+S, «‹» — назад к сцене,
и копии в сцене берут новый образец."""
import json

from pg_editor.core import prefabs, presets
from helpers import run
from test_prefabs import project                    # noqa: F401 — окно с проектом, ошибки — в win.told, без окон-сообщений


def test_open_edit_save_and_go_back(project, tmp_path):       # noqa: F811
    win = project
    ws, doc = win.workspace, win.doc
    cube = presets.create(doc, "cube")
    key = ws.prefabs.free_key("Box", set(doc.data["prefabs"]))
    prefabs.create(doc, cube, key)
    scene_file = tmp_path / "Main.pgscene"
    assert ws.save_to(str(scene_file)), win.told

    assert ws.stage.open(str(ws.prefabs.project / key))
    root = ws.stage.root
    assert ws.stage.key == key and doc.path is None
    assert doc.selection["scene"] == [root] and len(doc.data["scene"]) == 1
    assert run(win, "hierarchy")["prefab"] == "Box"
    doc.patch("x", "scene", root, ["components", "Transform", "Scale"], [2.0, 2.0, 2.0])
    assert ws.save()
    saved = json.loads((ws.prefabs.project / key).read_text(encoding="utf-8"))
    assert saved["items"][root]["components"]["Transform"]["Scale"] == [2.0, 2.0, 2.0]

    assert run(win, "prefab_close")
    assert ws.stage.key is None and doc.path == str(scene_file)
    assert run(win, "hierarchy")["prefab"] == ""
    copy = next(entity_id for entity_id, entity in doc.data["scene"].items() if (entity.get("source") or {}).get("prefab") == key and entity["parent"] is None)
    assert doc.data["scene"][copy]["components"]["Transform"]["Scale"] == [2.0, 2.0, 2.0]
