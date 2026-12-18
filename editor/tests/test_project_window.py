"""Окно «Проект» — на C# (engine/src/PG.Editor/ProjectFiles). Здесь — оно в редакторе: папки слева, файлы плиткой, двойной
щелчок открывает папку, F2 переименовывает, Ctrl+C и Delete достаются файлам, а не сцене. Что редактор делает по просьбе
окна — test_project_panel.py; плитки, выделение и перетаскивание — ProjectFilesTests на C#."""
import os

from PyQt6.QtCore import QEvent, QMimeData, Qt
from PyQt6.QtGui import QGuiApplication, QKeyEvent
from PyQt6.QtWidgets import QApplication

from helpers import pony
from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401

VIEW = "builtin:project"


def texts(view):
    return [draw["text"] for draw in view.picture.draws if draw.get("text")]


def middle(view, text, last=False):
    boxes = [draw["box"] for draw in view.picture.draws if draw.get("text") == text]
    box = boxes[-1 if last else 0]
    return box[0] + box[2] / 2, box[1] + box[3] / 2


def click(win, view, at, times=1):
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})
    for _ in range(times):
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True})
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})
    wait(lambda: not win.extensions.busy, 20000)


def press(view, key, mods=Qt.KeyboardModifier.NoModifier, scan=0):
    """Клавиша — самому виджету окна, как с клавиатуры: сначала «можно ли забрать у меню редактора», потом нажатие."""
    override = QKeyEvent(QEvent.Type.ShortcutOverride, int(key), mods, scan, 0, 0)
    override.ignore()
    QApplication.sendEvent(view, override)
    QApplication.sendEvent(view, QKeyEvent(QEvent.Type.KeyPress, int(key), mods, scan, 0, 0))
    return override.isAccepted()


@built
def test_project_window_shows_files_and_edits(game, tmp_path, monkeypatch):     # noqa: F811
    from PyQt6.QtCore import QFile
    from PyQt6.QtWidgets import QMessageBox
    win, link = game, game.files
    trash = []
    monkeypatch.setattr(QFile, "moveToTrash", lambda path: (trash.append(path), os.remove(path), (True, ""))[-1])
    monkeypatch.setattr(QMessageBox, "question", lambda *arguments, **options: QMessageBox.StandardButton.Yes)
    (tmp_path / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    (tmp_path / "Note.txt").write_text("")
    win.docks["project"].show()
    win.docks["project"].raise_()
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    wait(lambda: {"Scenes", "Red", "Note.txt"} <= set(texts(view)), 30000)       # своё расширение (.pgmat) не показано
    pause(500)
    if os.environ.get("PG_SHOT"):
        win.docks["project"].setFloating(True)
        win.docks["project"].resize(1000, 420)
        pause(800)
        win.docks["project"].grab().save(os.environ["PG_SHOT"])
    click(win, view, middle(view, "Note.txt"))
    wait(lambda: link.state()["selected"] == ["Note.txt"], 20000)
    scene = pony(win)
    win.doc.select("scene", [scene])
    assert press(view, Qt.Key.Key_C, Qt.KeyboardModifier.ControlModifier)          # Ctrl+C — файлу, а не объекту сцены
    held = lambda: [url.toLocalFile() for url in (QGuiApplication.clipboard().mimeData() or QMimeData()).urls()]      # noqa: E731
    wait(lambda: held() == [str(tmp_path / "Note.txt")], 20000)
    assert press(view, 0x0421, Qt.KeyboardModifier.ControlModifier, 54)            # Ctrl+С в русской раскладке — та же клавиша
    view.said.emit({"type": "mouse", "x": middle(view, "Note.txt")[0], "y": middle(view, "Note.txt")[1], "held": False})
    assert press(view, Qt.Key.Key_F2)                                              # F2: поле имени на месте
    wait(lambda: not win.extensions.busy, 20000)
    for letter in "s2":
        view.said.emit({"type": "text", "text": letter})
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: (tmp_path / "Notes2.txt").exists() and not (tmp_path / "Note.txt").exists(), 20000)
    wait(lambda: "Notes2.txt" in texts(view), 20000)
    assert press(view, Qt.Key.Key_Delete)                                          # Delete — файлу: в корзину
    wait(lambda: not (tmp_path / "Notes2.txt").exists(), 20000)
    assert scene in win.doc.data["scene"] and any(text.endswith("Notes2.txt") for text in trash)
    click(win, view, middle(view, "Scenes", last=True), times=2)                   # двойной щелчок по плитке папки
    wait(lambda: link.folder == tmp_path / "Scenes" and "Main" in texts(view), 20000)
    click(win, view, middle(view, "↑"))
    wait(lambda: link.folder == tmp_path, 20000)
    (tmp_path / "Later.txt").write_text("")                                        # файл появился на диске — окно увидело само
    wait(lambda: "Later.txt" in texts(view), 20000)
    if os.environ.get("PG_SHOT"):
        pause(500)
        win.docks["project"].grab().save(os.environ["PG_SHOT"].replace(".png", "_after.png"))
    assert not errors(win), errors(win)


@built
def test_menu_in_the_low_dock_creates_a_folder(game, tmp_path, monkeypatch):     # noqa: F811
    """Её 15.12: «Проект сломан. Нельзя создать папку». Окно «Проект» — низкая нижняя панель: меню, нарисованное внутри неё,
    уходило за край, и до пунктов было не дотянуться. Теперь меню — настоящее всплывающее окно редактора; здесь нажимаем
    его пункт так, как это делает человек: правая кнопка в окне обычной высоты, потом пункт меню."""
    from PyQt6.QtWidgets import QMenu
    from pg_editor.app import remote_menus
    win, link = game, game.files
    shown = []

    def choose(menu, _where):
        """Вместо человека: меню показали — выбираем «Новая папка»."""
        titles = [action.text() for action in menu.actions()]
        shown.append(titles)
        return next(action for action in menu.actions() if action.text() == "Новая папка")
    monkeypatch.setattr(remote_menus.QApplication, "platformName", staticmethod(lambda: "xcb"))
    monkeypatch.setattr(QMenu, "exec", choose)
    win.docks["project"].show()
    win.docks["project"].raise_()
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    wait(lambda: "Scenes" in texts(view), 30000)
    pause(500)
    assert view.height() < 400                                   # та самая низкая панель
    before = {path.name for path in tmp_path.iterdir()}
    view.said.emit({"type": "context", "x": view.width() - 60, "y": view.height() - 30})       # правая кнопка по пустому месту
    wait(lambda: {path.name for path in tmp_path.iterdir()} - before, 20000)
    made = ({path.name for path in tmp_path.iterdir()} - before).pop()
    assert (tmp_path / made).is_dir() and link.state()["rename"] == made      # папка создана и ждёт имени
    assert "Новая папка" in shown[0] and "Удалить" in shown[0] and "Новая папка" not in texts(view)      # меню — не внутри окна
    wait(lambda: not win.extensions.busy, 20000)
    for letter in "Лес":
        view.said.emit({"type": "text", "text": letter})
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: (tmp_path / "Лес").is_dir(), 20000)                 # имя новой папки печатают сразу, не стирая «Новая папка»
    assert not errors(win), errors(win)
