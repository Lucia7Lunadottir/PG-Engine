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
    """Двойной щелчок по заголовку дока — он на всё окно, остальные спрятаны; ещё раз — всё как было.
    Окна середины («Сцена»…) — тоже доки и разворачиваются так же."""
    from PyQt6.QtCore import QPoint, Qt
    from PyQt6.QtTest import QTest
    QApplication.processEvents()
    every = [*win.docks.values(), *(win.tabs.dock_of(page) for page in win.tabs.pages)]
    before = {dock.objectName(): dock.isVisible() for dock in every}
    big = win.maximizer
    for dock in (win.tabs.dock_of(win.scene_page), win.docks["inspector"]):
        QTest.mouseDClick(dock, Qt.MouseButton.LeftButton, pos=QPoint(20, 5))
        QApplication.processEvents()
        assert big.shown is dock and dock.isVisible() and not dock.isFloating() and dock.width() > win.width() * .9
        assert not any(other.isVisible() for other in every if other is not dock)
        win.reset_layout()
        QApplication.processEvents()
        assert {dock.objectName(): dock.isVisible() for dock in every} == before
    big.toggle(win.docks["hierarchy"])
    big.toggle_under_mouse()                                     # мышь где угодно: развёрнутое сворачивается
    assert big.saved is None and win.tabs.isVisible()


# --- окна середины — доки ----------------------------------------------------------------------------
def test_center_windows_are_docks(win):
    """Сцена, Игра, Интерфейс… — доки, сложенные вкладками к «Сцене»; раскладка как в Unity: Иерархия | Сцена | Свойства,
    снизу «Проект». Окно позади другой вкладки спрятано — «Игра» за «Сценой» не рисует зря."""
    QApplication.processEvents()
    scene = win.tabs.dock_of(win.scene_page)
    hierarchy, inspector, project = win.docks["hierarchy"], win.docks["inspector"], win.docks["project"]
    others = [win.tabs.dock_of(page) for page in win.tabs.pages if page is not win.scene_page]
    assert set(others) == set(win.tabifiedDockWidgets(scene))
    assert win.tabs.currentWidget() is win.scene_page and win.scene_page.isVisible() and not win.game_view.isVisible()
    assert hierarchy.x() < scene.x() < inspector.x() and project.y() > scene.y()
    assert scene.width() > hierarchy.width() and scene.width() > inspector.width()
    win.tabs.setCurrentWidget(win.game_view)
    QApplication.processEvents()
    assert win.game_view.isVisible() and not win.scene_page.isVisible() and win.section == "scene"
    win.tabs.setCurrentWidget(win.ui_page)
    QApplication.processEvents()
    assert win.section == win.ui_page.section and not win.game_view.isVisible()


def test_layout_comes_back_after_restart():
    """Закрыла редактор и открыла снова: доки на тех же местах, на виду те же вкладки — и окна середины, и нижние,
    и окна, которые появляются позже (Timeline на C#)."""
    from PyQt6.QtCore import QEvent, Qt
    from PyQt6.QtWidgets import QDockWidget
    from pg_editor.app.main_window import MainWindow
    from conftest import _themes

    def opened():
        window = MainWindow(_themes)
        window.show()
        QApplication.processEvents()
        return window

    def closed(window):
        window.doc.undo.setClean()
        window.workspace.can_discard = lambda: True
        window.close()
        window.deleteLater()
        QApplication.sendPostedEvents(None, QEvent.Type.DeferredDelete)

    first = opened()
    late = QDockWidget("Позже")
    late.setObjectName("late:window")
    first.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, late)
    first.splitDockWidget(first.docks["hierarchy"], late, Qt.Orientation.Vertical)      # утащила под «Иерархию»
    first.splitDockWidget(first.docks["hierarchy"], first.docks["texts"], Qt.Orientation.Vertical)
    first.tabs.setCurrentWidget(first.ui_page)
    first.docks["console"].raise_()
    QApplication.processEvents()
    texts_x, late_x = first.docks["texts"].x(), late.x()
    closed(first)

    second = opened()
    again = QDockWidget("Позже")
    again.setObjectName("late:window")
    second.addDockWidget(Qt.DockWidgetArea.RightDockWidgetArea, again)       # окно на C# появилось после раскладки
    second.tabifyDockWidget(second.docks["inspector"], again)               # и его код, как всегда, ставит к «Свойствам»
    QApplication.processEvents()
    try:
        assert second.ui_page.isVisible() and not second.scene_page.isVisible()
        assert second.tabs.currentWidget() is second.ui_page and second.section == second.ui_page.section
        shown = lambda name: not second.docks[name].visibleRegion().isEmpty()      # noqa: E731  нижние панели позади вкладки Qt не прячет
        assert shown("console") and not shown("project")
        assert second.docks["texts"].x() == texts_x < second.tabs.dock_of(second.ui_page).x()
        assert again.x() == late_x and again not in second.tabifiedDockWidgets(second.docks["inspector"])
    finally:
        closed(second)
