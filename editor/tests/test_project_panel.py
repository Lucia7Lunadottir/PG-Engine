from PyQt6.QtCore import QMimeData, QPointF, QSize, Qt, QUrl
from PyQt6.QtGui import QDropEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication, QLineEdit

from test_engine import wait
from test_prefabs import project  # noqa: F401


def test_tiles_navigation_and_sort(win, tmp_path):
    for name in ("b", "a"):
        (tmp_path / name).mkdir()
    (tmp_path / "a" / "x.cs").write_text("")
    panel = win.files
    panel.set_root(tmp_path)
    assert panel.views.currentWidget() is panel.tiles and not panel.up.isEnabled()
    model = panel.model
    wait(lambda: model.rowCount(model.index(str(tmp_path))) == 2)
    panel._open(panel.tiles, model.index(str(tmp_path / "a")))
    assert panel.folder == tmp_path / "a" and panel.where.text().endswith("/ a") and panel.up.isEnabled()
    panel.up.click()
    assert panel.folder == tmp_path
    panel.enter(tmp_path.parent)                # выше проекта нельзя
    assert panel.folder == tmp_path
    panel.tiles_action.setChecked(False)
    assert panel.views.currentWidget() is panel.tree
    for i in range(panel.sort.count()):
        panel.sort.activated.emit(i)
    QApplication.processEvents()


def test_every_tool_has_icon_and_tooltip(win):
    for name, action in win.scene_page.buttons.items():
        assert not action.icon().pixmap(QSize(24, 24)).toImage().allGray() or not action.icon().isNull(), name
        assert "<b>" in action.toolTip() and f"({win.viewport.tools[name].shortcut})" in action.toolTip()


def test_tiles_stand_in_a_grid(win, tmp_path):
    names = [f"Файл {n}.txt" for n in range(9)]
    for n, name in enumerate(names):
        (tmp_path / name).write_text("")
        if n % 2:
            (tmp_path / f"{name}.meta").write_text("")          # паспорта скрыты и дырок в сетке не оставляют
    panel = win.files
    panel.set_root(tmp_path)
    panel.tiles.resize(5 * panel.tiles.gridSize().width() + 30, 400)
    wait(lambda: panel.model.rowCount(panel.model.index(str(tmp_path))) == 13)
    QApplication.processEvents()

    def places():
        return [panel.tiles.visualRect(panel.model.index(str(tmp_path / n))).center() for n in names]
    before = places()
    step = panel.tiles.gridSize()
    columns = [round((p.x() - before[0].x()) / step.width()) for p in before]
    rows = [round((p.y() - before[0].y()) / step.height()) for p in before]
    wide = max(columns) + 1
    assert wide > 1 and list(zip(rows, columns)) == [divmod(n, wide) for n in range(9)]
    mime = QMimeData()                                          # утащить свой файл на пустое место нельзя
    mime.setUrls([QUrl.fromLocalFile(str(tmp_path / names[0]))])
    drop = QDropEvent(QPointF(300, 300), Qt.DropAction.CopyAction | Qt.DropAction.MoveAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    QApplication.sendEvent(panel.tiles.viewport(), drop)
    assert places() == before


def editor(panel):
    found = [w for w in panel.tiles.findChildren(QLineEdit) if w.isVisible()]
    return found[0] if found else None


def test_new_file_waits_for_its_name(project, tmp_path):        # noqa: F811
    win, panel = project, project.files
    win.assets.new_material(tmp_path)
    wait(lambda: editor(panel) is not None and editor(panel).selectedText() and not editor(panel).selectedText().endswith("pgmat"))     # выделено имя без расширения
    box = editor(panel)
    QTest.keyClicks(box, "Grass")
    QTest.keyClick(box, Qt.Key.Key_Return)
    wait(lambda: (tmp_path / "Grass.pgmat").exists() and win.doc.selection["materials"] == ["Grass.pgmat"])
    assert len(list(tmp_path.glob("*.pgmat"))) == 1 and win.inspector.section == "materials"
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert len(list(tmp_path.glob("*.pgmat"))) == 1             # прежний файл не вернулся
    win.shaders.new(tmp_path)                                   # Esc оставляет имя как есть
    wait(lambda: editor(panel) is not None)
    QTest.keyClick(editor(panel), Qt.Key.Key_Escape)
    wait(lambda: editor(panel) is None)
    assert len(list(tmp_path.glob("*.pgshader"))) == 1
    folder = panel.new_folder(tmp_path)
    wait(lambda: editor(panel) is not None)
    editor(panel).setText("Лес")
    QTest.keyClick(editor(panel), Qt.Key.Key_Return)
    wait(lambda: (tmp_path / "Лес").is_dir() and not folder.exists())


def test_copy_cut_paste_delete_and_drag(project, tmp_path, monkeypatch):      # noqa: F811
    """«Проект» как файловый менеджер: копия со своим паспортом; вырезать-вставить и перетащить — ссылки едут следом;
    удалить — в корзину (в тесте корзина подменена), с вопросом; пустая папка и с файлами — разные значки."""
    import json
    from pg_editor.core import presets
    from PyQt6.QtCore import QFile, QFileInfo
    from PyQt6.QtWidgets import QMessageBox
    win, panel = project, project.files
    trash = []
    monkeypatch.setattr(QFile, "moveToTrash", lambda path: (trash.append(path), __import__("os").remove(path), (True, ""))[-1])
    monkeypatch.setattr(QMessageBox, "question", lambda *a, **k: QMessageBox.StandardButton.Yes)
    (tmp_path / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    (tmp_path / "Box").mkdir()
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    win.renames.check()                                          # паспорт у файла есть
    ops = panel.ops
    ops.copy([tmp_path / "Red.pgmat"])
    ops.paste(tmp_path / "Box")
    assert (tmp_path / "Box/Red.pgmat").exists() and not (tmp_path / "Box/Red.pgmat.meta").exists()   # своего номера ещё нет — не чужой
    ops.cut([tmp_path / "Red.pgmat"])
    ops.paste(tmp_path / "Box")                                  # там уже есть Red — ляжет рядом под новым именем
    material = lambda: win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"]      # noqa: E731
    assert material() == "Box/Red 2.pgmat" and (tmp_path / "Box/Red 2.pgmat.meta").exists()
    (tmp_path / "Deep").mkdir()
    heard = []
    panel.drops.inside.connect(lambda paths, place: heard.append(paths))
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(tmp_path / "Box"))])
    drop = QDropEvent(QPointF(5, 5), Qt.DropAction.MoveAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    panel.drops.eventFilter(panel.tiles.viewport(), drop)       # бросили свою папку мышью над панелью
    wait(lambda: heard == [[str(tmp_path / "Box")]], 5000)
    ops.move([tmp_path / "Box"], tmp_path / "Deep")              # куда именно — решает место под мышью; здесь — сразу в Deep
    assert material() == "Deep/Box/Red 2.pgmat"
    ops.move([tmp_path / "Deep"], tmp_path / "Deep/Box")        # папку в саму себя — нельзя
    assert (tmp_path / "Deep/Box").is_dir()
    ops.delete([tmp_path / "Deep/Box/Red.pgmat"])
    assert not (tmp_path / "Deep/Box/Red.pgmat").exists() and any(p.endswith("Red.pgmat") for p in trash)
    icons = panel.model.iconProvider()
    (tmp_path / "Empty").mkdir()
    assert icons._has_files(QFileInfo(str(tmp_path / "Deep"))) and not icons._has_files(QFileInfo(str(tmp_path / "Empty")))
    assert json.loads((tmp_path / "Deep/Box/Red 2.pgmat").read_text())["Color"] == "#ff0000"


def test_tile_names_stay_visible_with_long_names_and_big_tiles(win, tmp_path):
    """Её «панель проекта перестаёт показывать имена»: длинное имя раздвигало плитки, крупные миниатюры съедали место имени."""
    names = ["A", "ОченьДлинноеИмяМатериалаБезПробелов.pgmat", "Длинное имя с пробелами для проверки.pgmat", "Ground_Grass_Albedo_4k.png"]
    for name in names:
        (tmp_path / name).write_text("{}") if "." in name else (tmp_path / name).mkdir()
    panel = win.files
    panel.resize(900, 300)
    panel.set_root(tmp_path)
    tiles, model = panel.tiles, panel.model
    wait(lambda: model.rowCount(model.index(str(tmp_path))) == len(names))
    line = tiles.fontMetrics().height()
    for size in (56, 96, 32):
        panel.resize_tiles(size)
        QTest.qWait(150)
        for row in range(len(names)):
            rect = tiles.visualRect(model.index(row, 0, tiles.rootIndex()))
            assert rect.width() <= tiles.gridSize().width(), (size, row, rect)              # не налезает на соседей
            assert rect.height() >= size + line, (size, row, rect)                           # под значком есть место имени
