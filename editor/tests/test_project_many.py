"""«Проект» (её 10.12): несколько файлов выделяются Ctrl и Shift и правятся вместе; папка под перетаскиваемыми файлами
обведена, и бросить можно и на папку в дереве слева."""
import json

from PyQt6.QtCore import QEvent, QMimeData, QPointF, Qt, QUrl
from PyQt6.QtGui import QDragMoveEvent, QDropEvent
from PyQt6.QtTest import QTest

from test_engine import wait
from test_play import pause
from test_prefabs import project  # noqa: F401


def _tile(panel, name):
    index = panel.model.index(str(panel.folder / name))
    wait(lambda: panel.tiles.visualRect(panel.model.index(str(panel.folder / name))).isValid(), 5000)
    return panel.model.index(str(panel.folder / name))


def test_ctrl_click_selects_many_and_edits_them_together(project, tmp_path):   # noqa: F811
    win, panel = project, project.files
    for name, color in (("Red", "#ff0000"), ("Blue", "#0000ff")):
        (tmp_path / f"{name}.pgmat").write_text(json.dumps({"Color": color}))
    panel.enter(tmp_path)
    many = []
    panel.picked_many.connect(many.append)
    red, blue = _tile(panel, "Red.pgmat"), _tile(panel, "Blue.pgmat")
    QTest.mouseClick(panel.tiles.viewport(), Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier, panel.tiles.visualRect(red).center())
    assert win.inspector.ids == ["Red.pgmat"] and not many
    QTest.mouseClick(panel.tiles.viewport(), Qt.MouseButton.LeftButton, Qt.KeyboardModifier.ControlModifier, panel.tiles.visualRect(blue).center())
    assert sorted(many[-1]) == sorted(str(tmp_path / n) for n in ("Red.pgmat", "Blue.pgmat"))
    assert win.inspector.section == "materials" and sorted(win.inspector.ids) == ["Blue.pgmat", "Red.pgmat"]
    win.inspector.edits.patch(list(win.inspector.ids), ("Color",), "#00ff00")          # одно поле — у обоих
    win.workspace.save()
    assert {json.loads((tmp_path / f"{n}.pgmat").read_text())["Color"] for n in ("Red", "Blue")} == {"#00ff00"}


def _drag(panel, view, point, path, kind=QEvent.Type.DragMove):
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(path))])
    make = QDropEvent if kind == QEvent.Type.Drop else QDragMoveEvent
    event = make(QPointF(point), Qt.DropAction.MoveAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    panel.drops.eventFilter(view.viewport(), event)


def test_folder_under_dragged_file_is_marked(project, tmp_path):  # noqa: F811
    panel = project.files
    (tmp_path / "Box").mkdir()
    (tmp_path / "Red.pgmat").write_text("{}")
    panel.enter(tmp_path)
    box, red = _tile(panel, "Box"), _tile(panel, "Red.pgmat")
    mark = panel.drops.mark
    _drag(panel, panel.tiles, panel.tiles.visualRect(box).center(), tmp_path / "Red.pgmat")
    assert mark.marks(panel.tiles, box)                              # над папкой — обведена
    _drag(panel, panel.tiles, panel.tiles.visualRect(red).center(), tmp_path / "Red.pgmat")
    assert not mark.marks(panel.tiles, box) and not mark.marks(panel.tiles, red)   # над файлом — ничего
    _drag(panel, panel.tiles, panel.tiles.visualRect(box).center(), tmp_path / "Red.pgmat")
    panel.drops.eventFilter(panel.tiles.viewport(), QEvent(QEvent.Type.DragLeave))
    assert not mark.marks(panel.tiles, box)                          # ушла мышь — рамки нет


def test_drop_on_folder_in_tree(project, tmp_path):               # noqa: F811
    panel = project.files
    (tmp_path / "Box").mkdir()
    (tmp_path / "Red.pgmat").write_text("{}")
    tree = panel.folders
    folders = sum(p.is_dir() and not p.name.startswith(".") for p in tmp_path.iterdir())       # у нового проекта свои папки: ждём, пока дерево прочтёт все
    wait(lambda: tree.files.rowCount(tree.rootIndex()) == folders, 5000)
    where = tree.visualRect(tree.files.index(str(tmp_path / "Box"))).center()
    _drag(panel, tree, where, tmp_path / "Red.pgmat")
    assert panel.drops.mark.marks(tree, tree.files.index(str(tmp_path / "Box")))
    _drag(panel, tree, where, tmp_path / "Red.pgmat", QEvent.Type.Drop)
    wait(lambda: (tmp_path / "Box/Red.pgmat").exists(), 5000)
    assert not panel.drops.mark.marks(tree, tree.files.index(str(tmp_path / "Box")))


def test_delete_key_works_although_the_main_menu_has_it_too(project, tmp_path, monkeypatch):    # noqa: F811
    """Её 10.12: «Delete не работает в "Проекте"» — у главного окна тоже Delete (удалить объект), и Qt не делал ничего."""
    from PyQt6.QtCore import QFile
    from PyQt6.QtWidgets import QMessageBox
    from test_play import pause
    trash = []
    monkeypatch.setattr(QFile, "moveToTrash", lambda path: (trash.append(path), __import__("os").remove(path), (True, ""))[-1])
    monkeypatch.setattr(QMessageBox, "question", lambda *a, **k: QMessageBox.StandardButton.Yes)
    panel = project.files
    (tmp_path / "Red.pgmat").write_text("{}")
    panel.enter(tmp_path)
    red = _tile(panel, "Red.pgmat")
    QTest.mouseClick(panel.tiles.viewport(), Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier, panel.tiles.visualRect(red).center())
    panel.tiles.setFocus()
    QTest.keyClick(panel.tiles, Qt.Key.Key_Delete)
    pause(200)
    assert not (tmp_path / "Red.pgmat").exists() and any(p.endswith("Red.pgmat") for p in trash)


def test_select_all_takes_files_not_scene_objects(project, tmp_path):   # noqa: F811
    """Ctrl+A в «Проекте» брал объекты сцены (у главного окна та же клавиша) — теперь все файлы папки, и «Свойства» правят их вместе."""
    win, panel = project, project.files
    for name in ("A", "B", "C"):
        (tmp_path / f"{name}.pgmat").write_text(json.dumps({"Color": "#ffffff"}))
    panel.enter(tmp_path)
    for name in ("A", "B", "C"):                                 # папка дочитана: файлы приходят от системы по одному
        _tile(panel, f"{name}.pgmat")
    wait(lambda: panel.model.rowCount(panel.tiles.rootIndex()) >= 3, 3000)
    pause(500)                                                   # дочитав папку, панель заново ставит её корень — и снимает выделение
    many, before = [], dict(win.doc.selection)
    panel.picked_many.connect(many.append)
    panel.tiles.setFocus()
    QTest.keyClick(panel.tiles, Qt.Key.Key_A, Qt.KeyboardModifier.ControlModifier)
    wait(lambda: many, 3000)
    assert {p.rsplit("/", 1)[1] for p in many[-1]} >= {"A.pgmat", "B.pgmat", "C.pgmat"}
    assert win.inspector.section == "materials" and win.doc.selection["scene"] == before["scene"]
