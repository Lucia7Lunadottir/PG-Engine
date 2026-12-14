from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QMouseEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

LEFT, RIGHT = Qt.MouseButton.LeftButton, Qt.MouseButton.RightButton


def drag(widget, a, b, button=LEFT, steps=5):
    """Настоящее перетаскивание мышью (QTest не умеет двигать с нажатой кнопкой)."""
    a, b = QPointF(a), QPointF(b)
    QTest.mousePress(widget, button, pos=a.toPoint())
    for i in range(1, steps + 1):
        pos = a + (b - a) * i / steps
        QApplication.sendEvent(widget, QMouseEvent(
            QMouseEvent.Type.MouseMove, pos, QPointF(widget.mapToGlobal(pos.toPoint())),
            Qt.MouseButton.NoButton, button, Qt.KeyboardModifier.NoModifier))
    QTest.mouseRelease(widget, button, pos=b.toPoint())


def pony(win):
    return next(i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony")


def rows(win):
    """Строки «Иерархии» (окно — на C#): то, что редактор отдаёт ему командой hierarchy. {id: строка}."""
    return {row["id"]: row for row in win.hierarchy.state()["rows"]}


def entity_mime(ids):
    """То, что несёт перетаскивание объектов из «Иерархии»: их id."""
    from PyQt6.QtCore import QMimeData
    from pg_editor.core.mime import ENTITY
    data = QMimeData()
    data.setData(ENTITY, ",".join(ids).encode())
    return data
