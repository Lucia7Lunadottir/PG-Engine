"""Русская раскладка: всё работает без переключения на английскую."""
import pytest
from PyQt6.QtCore import QEvent, Qt
from PyQt6.QtGui import QKeyEvent
from PyQt6.QtWidgets import QApplication

from helpers import pony
from pg_editor.app.layout_keys import LayoutKeys
from pg_editor.widgets.keys import latin_key

CTRL, NONE = Qt.KeyboardModifier.ControlModifier, Qt.KeyboardModifier.NoModifier
# русская буква, место клавиши, английская на этом месте
TS, U, K, YI, VE, ES, YA = (0x0426, 25), (0x0423, 26), (0x041A, 27), (0x042B, 39), (0x0412, 40), (0x0421, 54), (0x042F, 52)


@pytest.fixture
def keys(win):
    app = QApplication.instance()
    keeper = LayoutKeys(app)
    app.installEventFilter(keeper)
    win.activateWindow()
    QApplication.processEvents()
    yield lambda widget, key, mods=NONE: press(widget, key, mods)
    app.removeEventFilter(keeper)


def press(widget, key, mods):
    widget.setFocus()
    QApplication.processEvents()
    assert QApplication.focusWidget() is widget
    code, scan = key
    QApplication.sendEvent(widget, QKeyEvent(QEvent.Type.KeyPress, code, mods, scan, 0, 0, "" if mods else chr(code).lower()))


def test_tools(win, keys):
    for key, tool in ((U, "rotate"), (K, "scale"), (TS, "move"), (YA, "zone")):
        keys(win.viewport, key)
        assert win.viewport.tool.name == tool


def test_commands(win, keys, monkeypatch):
    saved = []
    monkeypatch.setattr(win.workspace, "save_to", lambda path: saved.append(path) or True)
    win.doc.path = "x.pgscene"
    keys(win.viewport, YI, CTRL)                                  # Ctrl+Ы
    assert saved
    win.doc.select("scene", [pony(win)])
    count = len(win.doc.data["scene"])
    keys(win.viewport, VE, CTRL)                                  # Ctrl+В = дублировать
    assert len(win.doc.data["scene"]) == count + 1
    keys(win.viewport, YA, CTRL)                                  # Ctrl+Я = отменить
    assert len(win.doc.data["scene"]) == count


def test_typing_russian_stays_typing(win, keys):
    from PyQt6.QtWidgets import QLineEdit
    box = QLineEdit(win)                                          # любое поле ввода редактора
    box.show()
    for key in (TS, U, K):
        keys(box, key)
    assert box.text() == "цук" and win.viewport.tool.name == "move"
    box.selectAll()
    keys(box, ES, CTRL)                                           # Ctrl+С копирует текст, а не объект
    assert QApplication.clipboard().text() == "цук"
    box.clear()


def test_english_layout_is_left_to_qt():
    """Иначе команда сработала бы дважды."""
    for key in (Qt.Key.Key_W, Qt.Key.Key_F5, Qt.Key.Key_Delete):
        assert latin_key(QKeyEvent(QEvent.Type.KeyPress, int(key), NONE, 25, 0, 0)) is None


def test_flying_in_russian_layout_is_not_tools(win, keys):
    """Правая кнопка зажата: Ц, У, Й — полёт, а не смена инструмента."""
    from PyQt6.QtTest import QTest
    view, tool = win.viewport, win.viewport.tool.name
    QTest.mousePress(view, Qt.MouseButton.RightButton)
    for key, name in ((TS, "Key/W"), (U, "Key/E")):
        keys(view, key)
        assert name in view.fly.held
    assert view.tool.name == tool
    QTest.mouseRelease(view, Qt.MouseButton.RightButton)
    keys(view, U)
    assert view.tool.name == "rotate"                            # отпустили — снова инструменты


# --- развернуть панель ---------------------------------------------------------------------------
def test_panel_maximizes_and_comes_back(win):
    from PyQt6.QtCore import QPoint, Qt
    from PyQt6.QtTest import QTest
    QApplication.processEvents()
    before = {name: dock.isVisible() for name, dock in win.docks.items()}
    bar, big = win.tabs.tabBar(), win.maximizer
    QTest.mouseDClick(bar, Qt.MouseButton.LeftButton, pos=bar.tabRect(0).center())
    QApplication.processEvents()
    assert big.shown is win.tabs and win.tabs.isVisible() and not any(dock.isVisible() for dock in win.docks.values())
    QTest.mouseDClick(bar, Qt.MouseButton.LeftButton, pos=bar.tabRect(0).center())
    QApplication.processEvents()
    assert {name: dock.isVisible() for name, dock in win.docks.items()} == before
    dock = win.docks["inspector"]
    QTest.mouseDClick(dock, Qt.MouseButton.LeftButton, pos=QPoint(20, 5))
    QApplication.processEvents()
    assert dock.isVisible() and not dock.isFloating() and not win.tabs.isVisible() and dock.width() > win.width() * .9
    win.reset_layout()
    QApplication.processEvents()
    assert win.tabs.isVisible() and {name: dock.isVisible() for name, dock in win.docks.items()} == before
    big.toggle(win.docks["hierarchy"])
    big.toggle_under_mouse()                                     # мышь где угодно: развёрнутое сворачивается
    assert big.saved is None and win.tabs.isVisible()
