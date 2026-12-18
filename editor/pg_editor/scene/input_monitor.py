"""Что нажато в идущей игре: кнопка 🎮 в окне «Игра». Видно, дошла ли клавиша и какое действие она вызвала."""
from PyQt6.QtCore import QRect, Qt, QTimer
from PyQt6.QtGui import QColor
from PyQt6.QtWidgets import QToolButton

from ..kit import call, tr


class InputMonitor(QToolButton):
    def __init__(self, view):
        super().__init__(view)
        self.view = view
        self.session = None
        self.state = {}
        self.setText("🎮")
        self.setCheckable(True)
        self.setFocusPolicy(Qt.FocusPolicy.NoFocus)
        call(self.setToolTip, tr("play.input_monitor"))
        self.toggled.connect(lambda _on: self._ask())

    def use(self, session):
        """Игра запустилась; None — остановилась."""
        self.session = session
        self.state = {}
        self._ask()

    def _ask(self):
        session = self.session
        if session and self.isChecked():
            session.controls.connect(self._show, Qt.ConnectionType.UniqueConnection)
            session.ready.connect(lambda _device: QTimer.singleShot(0, self._send))
        if session and (self.isChecked() or self.state):
            self._send()
        self.state = {}
        self.view.update()

    def _send(self):
        if self.session:
            self.session.send(type="watch_input", on=self.isChecked())

    def _show(self, state):
        if self.isChecked():
            self.state = state
            self.view.update()

    def report(self):
        if not self.state:
            return ""
        lines = [f"{self.state['device']}   [{', '.join(self.state['maps'])}]", " ".join(text.split("/")[-1] for text in self.state["pressed"]) or "—", ""]
        for name, (x, y, held) in self.state["values"].items():
            lines.append(f"{'●' if held else '○'} {name}" + (f"   {x:.2f}  {y:.2f}" if x or y else ""))
        return "\n".join(lines)

    def paint(self, painter, area):
        if self.isChecked() and (text := self.report()):
            box = painter.boundingRect(QRect(area.left() + 24, area.top() + 64, area.width() - 48, area.height() - 80), Qt.AlignmentFlag.AlignLeft, text)
            painter.fillRect(box.adjusted(-12, -10, 12, 10), QColor(0, 0, 0, 150))
            painter.drawText(box, Qt.AlignmentFlag.AlignLeft, text)
