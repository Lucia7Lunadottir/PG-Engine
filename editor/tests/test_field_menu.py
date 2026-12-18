"""Меню поля «Свойств» (копировать, вставить, сбросить) — в самом окне, в его вкладке, каждый пункт."""
from PyQt6.QtCore import QPoint, Qt
from PyQt6.QtGui import QContextMenuEvent
from PyQt6.QtWidgets import QAbstractSpinBox, QApplication, QMenu
from pg_editor.kit import tr
from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401


def right_click(widget):
    QApplication.sendEvent(widget, QContextMenuEvent(QContextMenuEvent.Reason.Mouse, QPoint(5, 5), widget.mapToGlobal(QPoint(5, 5))))


@built
def test_field_menu_in_the_real_inspector_tab(game, monkeypatch):     # noqa: F811
    """Меню поля в самих «Свойствах», в их вкладке справа: правая кнопка по подписи → Копировать / Вставить / Сбросить."""
    win = game
    win.resize(1600, 900)
    win.show()
    wait(lambda: "builtin:inspector" in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views["builtin:inspector"]
    assert not win.docks["inspector"].isFloating()
    sky = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Sky" in entity["components"])
    value = lambda: win.doc.data["scene"][sky]["components"]["Sky"]["Intensity"]       # noqa: E731
    win.doc.select("scene", [sky])
    wait(lambda: view.widget_of("Intensity") is not None, 20000)
    win.doc.patch("x", "scene", sky, ["components", "Sky", "Intensity"], 0.25)
    wait(lambda: any(box.value() == 0.25 for box in view.findChildren(QAbstractSpinBox)), 20000)      # окно уже показывает новое
    pause(300)
    monkeypatch.setattr(QApplication, "platformName", staticmethod(lambda: "xcb"))
    seen, pick = [], [str(tr("field.copy"))]
    def chosen(menu, *_a):
        seen.append([(action.text(), action.isEnabled()) for action in menu.actions() if not action.isSeparator()])
        return next(action for action in menu.actions() if action.text() == pick[0])
    monkeypatch.setattr(QMenu, "exec", chosen)
    right_click(view.widget_of("Intensity"))
    wait(lambda: len(seen) == 1, 20000)
    assert [text for text, _on in seen[0]] == [str(tr(text_key)) for text_key in ("field.copy", "field.paste", "field.reset")]
    assert QApplication.clipboard().text() == "0.25" and value() == 0.25
    pick[0] = str(tr("field.reset"))
    right_click(view.widget_of("Intensity"))
    wait(lambda: value() == 1, 20000)
    pick[0] = str(tr("field.paste"))
    right_click(view.widget_of("Intensity"))
    wait(lambda: value() == 0.25, 20000)
    assert not errors(win), errors(win)
