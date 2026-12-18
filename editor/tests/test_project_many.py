"""«Проект» (её 10.12): несколько файлов выделяются Ctrl и Shift и правятся вместе. Само выделение мышью, рамкой и Ctrl+A
делает окно на C# (ProjectFilesTests); здесь — что редактор делает, когда окно говорит «выделили эти»."""
import json

from helpers import run
from test_prefabs import project  # noqa: F401


def test_many_selected_files_are_edited_together(project, tmp_path):   # noqa: F811
    win, link = project, project.files
    for name, color in (("Red", "#ff0000"), ("Blue", "#0000ff")):
        (tmp_path / f"{name}.pgmat").write_text(json.dumps({"Color": color}))
    link.enter(tmp_path)
    many = []
    link.picked_many.connect(many.append)
    run(win, "project_select", paths=["Red.pgmat"], clicked="Red.pgmat")               # щелчок
    assert win.inspector.ids == ["Red.pgmat"] and not many
    run(win, "project_select", paths=["Red.pgmat", "Blue.pgmat"], clicked="Blue.pgmat")     # Ctrl+щелчок
    assert sorted(many[-1]) == sorted(str(tmp_path / file_name) for file_name in ("Red.pgmat", "Blue.pgmat"))
    assert win.inspector.section == "materials" and sorted(win.inspector.ids) == ["Blue.pgmat", "Red.pgmat"]
    win.inspector.edits.patch(list(win.inspector.ids), ("Color",), "#00ff00")          # одно поле — у обоих
    win.workspace.save()
    assert {json.loads((tmp_path / f"{material_name}.pgmat").read_text())["Color"] for material_name in ("Red", "Blue")} == {"#00ff00"}


def test_select_all_takes_files_not_scene_objects(project, tmp_path):   # noqa: F811
    """Ctrl+A в «Проекте» — все файлы папки, а не объекты сцены: выделение без щелчка тоже ведёт к правке вместе."""
    win, link = project, project.files
    for name in ("A", "B", "C"):
        (tmp_path / f"{name}.pgmat").write_text(json.dumps({"Color": "#ffffff"}))
    link.enter(tmp_path)
    many, before = [], dict(win.doc.selection)
    link.picked_many.connect(many.append)
    everything = [file["path"] for file in link.state()["files"]]
    run(win, "project_select", paths=everything)                 # так окно говорит о Ctrl+A и о рамке: без «по кому щёлкнули»
    chosen = {path.rsplit("/", 1)[1] for path in many[-1]}
    assert chosen >= {"A.pgmat", "B.pgmat", "C.pgmat"} and "Scenes" not in chosen      # папки в правку не идут
    assert win.inspector.section == "materials" and win.doc.selection["scene"] == before["scene"]
    assert set(link.state()["selected"]) == set(everything)
