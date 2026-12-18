"""Окно «Проект» — на C# (engine/src/PG.Editor/ProjectFiles). Здесь — что редактор ему отдаёт и что делает по его просьбе:
папки, сортировка, поиск, имена, копирование и корзина. Само окно в редакторе — test_project_window.py; плитки, выделение
и перетаскивание — ProjectFilesTests на C#."""
import json

from PyQt6.QtCore import QSize

from helpers import run
from pg_editor.app import project_shown
from test_engine import wait
from test_prefabs import project  # noqa: F401


def names(win):
    """Имена файлов справа, как их видит окно."""
    return [file["name"] for file in win.files.state()["files"]]


def test_tiles_navigation_and_sort(win, tmp_path):
    for name in ("b", "a"):
        (tmp_path / name).mkdir()
    (tmp_path / "a" / "x.cs").write_text("")
    (tmp_path / "Zebra.png").write_text("")
    (tmp_path / "apple.txt").write_text("")
    assert win.files.state()["root"] == ""                       # проект не открыт: окно покажет подсказку
    link = win.files
    link.set_root(tmp_path)
    state = link.state()
    assert state["tiles"] and not state["up"] and state["where"] == tmp_path.name
    assert names(win) == ["a", "b", "apple.txt", "Zebra.png"]    # папки первыми, дальше по имени без учёта регистра
    run(win, "project_open", path="a")                           # двойной щелчок по папке
    assert link.folder == tmp_path / "a" and link.state()["where"].endswith("/ a") and link.state()["up"]
    assert names(win) == ["x"]                                   # у своих файлов расширение не показано
    run(win, "project_enter", path="")
    assert link.folder == tmp_path
    link.enter(tmp_path.parent)                                  # выше проекта нельзя
    assert link.folder == tmp_path
    run(win, "project_look", tiles=False)
    assert not link.state()["tiles"]
    run(win, "project_look", sort="type")
    assert names(win) == ["a", "b", "Zebra.png", "apple.txt"]
    run(win, "project_look", sort="date", size=500)
    assert link.state()["size"] == 96 and set(names(win)) == {"a", "b", "Zebra.png", "apple.txt"}
    run(win, "project_look", search="X.C", sort="name")          # поиск — по всему проекту, без учёта регистра
    found = link.state()["files"]
    assert [(found_file["path"], found_file["where"]) for found_file in found] == [("a/x.cs", "a")]
    run(win, "project_look", search="")
    tree = {row["path"]: row for row in link.state()["tree"]}
    assert list(tree) == ["", "a", "b"] and tree[""]["open"] and tree[""]["name"] == tmp_path.name
    (tmp_path / "a" / "deep").mkdir()
    run(win, "project_toggle", path="a")
    assert [row["path"] for row in link.state()["tree"]] == ["", "a", "a/deep", "b"]


def test_every_tool_has_icon_and_tooltip(win):
    for name, action in win.scene_page.buttons.items():
        assert not action.icon().pixmap(QSize(24, 24)).toImage().allGray() or not action.icon().isNull(), name
        assert "<b>" in action.toolTip() and f"({win.viewport.tools[name].shortcut})" in action.toolTip()


def test_service_and_hidden_files_are_not_shown_and_folders_differ(win, tmp_path):
    for step in range(4):
        (tmp_path / f"Файл {step}.txt").write_text("")
        (tmp_path / f"Файл {step}.txt.meta").write_text("")         # паспорта скрыты
    (tmp_path / ".hidden").write_text("")
    (tmp_path / "Empty").mkdir()
    (tmp_path / "Full").mkdir()
    (tmp_path / "Full/a.txt").write_text("")
    win.files.set_root(tmp_path)
    rows = {file["name"]: file for file in win.files.state()["files"]}
    assert list(rows) == ["Empty", "Full", *(f"Файл {step}.txt" for step in range(4))]
    assert rows["Empty"]["icon"] != rows["Full"]["icon"]         # пустая папка и с файлами — разные значки
    assert all(json and row["icon"].endswith(".png") for row in rows.values())
    assert project_shown.has_files(tmp_path / "Full") and not project_shown.has_files(tmp_path / "Empty")


def test_pictures_get_thumbnails(win, tmp_path):
    from PyQt6.QtGui import QColor, QImage
    image = QImage(256, 128, QImage.Format.Format_ARGB32)
    image.fill(QColor("#ff0000"))
    image.save(str(tmp_path / "Red.png"))
    win.files.set_root(tmp_path)
    first = win.files.state()["files"][0]["icon"]                # пока миниатюра рисуется — обычный значок
    wait(lambda: win.files.state()["files"][0]["icon"] != first or "thumbs" in first, 10000)
    thumb = QImage(win.files.state()["files"][0]["icon"])
    assert "thumbs" in win.files.state()["files"][0]["icon"] and max(thumb.width(), thumb.height()) <= 96
    assert thumb.pixelColor(thumb.width() // 2, thumb.height() // 2).name() == "#ff0000"


def test_new_file_waits_for_its_name(project, tmp_path):        # noqa: F811
    win, link = project, project.files
    win.assets.new_material(tmp_path)
    state = link.state()
    made = state["rename"]                                       # окно откроет поле имени у нового файла
    assert made.endswith(".pgmat") and state["selected"] == [made] and state["asked"] > 0
    assert run(win, "project_rename", path=made, name="Grass") == "Grass.pgmat"      # расширение само не потерялось
    run(win, "project_named")
    wait(lambda: (tmp_path / "Grass.pgmat").exists() and win.doc.selection["materials"] == ["Grass.pgmat"])
    assert len(list(tmp_path.glob("*.pgmat"))) == 1 and win.inspector.section == "materials" and link.state()["rename"] == ""
    win.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert len(list(tmp_path.glob("*.pgmat"))) == 1             # прежний файл не вернулся
    win.shaders.new(tmp_path)                                   # Esc оставляет имя как есть
    assert link.state()["rename"].endswith(".pgshader")
    run(win, "project_named")
    assert link.state()["rename"] == "" and len(list(tmp_path.glob("*.pgshader"))) == 1
    folder = link.new_folder(tmp_path)
    assert link.state()["rename"] == folder.name
    assert run(win, "project_rename", path=folder.name, name="Лес") == "Лес"
    run(win, "project_named")
    assert (tmp_path / "Лес").is_dir() and not folder.exists()
    assert run(win, "project_rename", path="Лес", name="a/b") == "" and run(win, "project_rename", path="Лес", name="  ") == ""       # такое имя не годится
    (tmp_path / "Other").mkdir()
    assert run(win, "project_rename", path="Лес", name="Other") == ""        # занято


def test_copy_cut_paste_delete_and_drag(project, tmp_path, monkeypatch):      # noqa: F811
    """«Проект» как файловый менеджер: копия со своим паспортом; вырезать-вставить и перетащить — ссылки едут следом;
    удалить — в корзину (в тесте корзина подменена), с вопросом."""
    from pg_editor.core import presets
    from PyQt6.QtCore import QFile
    from PyQt6.QtWidgets import QMessageBox
    win, link = project, project.files
    trash = []
    monkeypatch.setattr(QFile, "moveToTrash", lambda path: (trash.append(path), __import__("os").remove(path), (True, ""))[-1])
    monkeypatch.setattr(QMessageBox, "question", lambda *arguments, **options: QMessageBox.StandardButton.Yes)
    (tmp_path / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    (tmp_path / "Box").mkdir()
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    win.renames.check()                                          # паспорт у файла есть
    run(win, "project_select", paths=["Red.pgmat"], clicked="Red.pgmat")
    run(win, "project_do", do="copy")                            # Ctrl+C: выделенное
    run(win, "project_do", do="paste", path="Box")               # вставить в папку под мышью
    assert (tmp_path / "Box/Red.pgmat").exists() and not (tmp_path / "Box/Red.pgmat.meta").exists()   # своего номера ещё нет — не чужой
    run(win, "project_do", do="cut")
    run(win, "project_do", do="paste", path="Box")               # там уже есть Red — ляжет рядом под новым именем
    material = lambda: win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"]      # noqa: E731
    assert material() == "Box/Red 2.pgmat" and (tmp_path / "Box/Red 2.pgmat.meta").exists()
    (tmp_path / "Deep").mkdir()
    run(win, "project_move", paths=["Box"], folder="Deep")       # перетащили папку на папку
    assert material() == "Deep/Box/Red 2.pgmat"
    run(win, "project_move", paths=["Deep"], folder="Deep/Box")  # папку в саму себя — нельзя
    assert (tmp_path / "Deep/Box").is_dir()
    run(win, "project_drop", files=[str(tmp_path / "Deep/Box/Red 2.pgmat")], folder="")       # свой файл, вынесенный и брошенный обратно, — переложить
    assert material() == "Red 2.pgmat"
    run(win, "project_enter", path="Deep/Box")
    run(win, "project_select", paths=["Deep/Box/Red.pgmat"])
    run(win, "project_do", do="delete")                          # Delete: выделенное — в корзину
    assert not (tmp_path / "Deep/Box/Red.pgmat").exists() and any(text.endswith("Red.pgmat") for text in trash)
    assert link.state()["selected"] == []
    assert json.loads((tmp_path / "Red 2.pgmat").read_text())["Color"] == "#ff0000"


def test_menu_offers_what_fits(project, tmp_path):               # noqa: F811
    win = project
    (tmp_path / "Hero.fbx").write_text("")
    empty = run(win, "project_menu")
    titles = [item["title"] for item in empty]
    assert [item["do"] for item in empty[:3]] == ["folder", "scene", "material"] and "Сцену" in titles and "" in titles      # «Создать…», черта, действия
    assert "Переименовать" not in titles                         # на пустом месте переименовывать нечего
    assert not next(item for item in empty if item["do"] == "copy")["on"]  # ничего не выделено
    run(win, "project_select", paths=["Hero.fbx"], clicked="Hero.fbx")
    model = run(win, "project_menu", path="Hero.fbx")
    assert {"rename", "convert"} <= {item["do"] for item in model} and next(item for item in model if item["do"] == "copy")["on"]
    run(win, "project_do", do="rename", path="Hero.fbx")
    assert win.files.state()["rename"] == "Hero.fbx"


def test_outside_paths_are_refused(project):                     # noqa: F811
    import pytest
    from pg_editor.app.remote_base import RemoteError
    for command, with_ in (("project_enter", {"path": "../.."}), ("project_open", {"path": "/etc/passwd"}), ("project_move", {"paths": ["../x"], "folder": ""})):
        with pytest.raises(RemoteError):
            run(project, command, **with_)


def test_missing_folder_is_refused(project):                    # noqa: F811
    """Её 16.12: путь в «Проекте» можно ввести текстом. Нет такой папки — ошибка (строка пути краснеет), папка прежняя."""
    import pytest
    from pg_editor.app.remote_base import RemoteError
    before = run(project, "project_state")["folder"]
    with pytest.raises(RemoteError):
        run(project, "project_enter", path="No/Such/Folder")
    assert run(project, "project_state")["folder"] == before

