"""Колесо мыши над «Свойствами» прокручивает панель, а не меняет числа под курсором (её 10.12: хвост Пони затрясся,
потому что Damping и Inertia сами стали 0, Radius 0.52, ветер −0.2 — всё шагами колеса)."""
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtGui import QWheelEvent
from PyQt6.QtWidgets import QApplication

from pg_editor.core.schema import Field
from pg_editor.widgets.fields import EDITORS


def wheel(widget, notches):
    centre = QPointF(widget.rect().center())
    event = QWheelEvent(centre, QPointF(widget.mapToGlobal(centre.toPoint())), QPoint(), QPoint(0, 120 * notches),
                        Qt.MouseButton.NoButton, Qt.KeyboardModifier.NoModifier, Qt.ScrollPhase.NoScrollPhase, False)
    QApplication.sendEvent(widget, event)
    return event.isAccepted()


def test_wheel_changes_a_number_only_after_a_click_in_it():
    edits = []
    editor = EDITORS["float"](Field("Damping", "float", .2, min=0, max=1))
    editor.set_value(.2)
    editor.edited.connect(edits.append)
    editor.show()
    for target in (editor.box, editor.slider, editor.label()):
        assert not wheel(target, -3)                               # не принято — достаётся панели, она прокручивается
    assert edits == []
    editor.box.setFocus()
    QApplication.processEvents()
    if editor.box.hasFocus():                                      # без окна на экране фокус может не дойти
        wheel(editor.box, -1)
        assert edits and abs(edits[-1] - .1) < 1e-6
