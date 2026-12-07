"""Окно «Игра»: идущая игра, а пока она стоит — то, что видит камера."""
import time

from PyQt6.QtCore import QElapsedTimer, QEvent, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QWidget

from ..kit import qt, tr
from ..widgets.keys import button_name, key_name

FRAME_TIME = 8                  # мс между просьбами о кадре: не больше ~120 кадров в секунду
FPS_PERIOD = 500
SETTLE = 2.0                    # сколько секунд после правки ещё перерисовывать: камера доезжает плавно


class GameView(QWidget):
    section = "scene"
    visibility = pyqtSignal()

    def __init__(self):
        super().__init__()
        self.session, self.playing, self.image, self.fps, self.count, self.busy_until = None, False, None, 0, 0, 0.0
        self.pressed, self.mouse = set(), None
        self.clock, self.timer = QElapsedTimer(), QTimer(self)
        self.timer.setInterval(FRAME_TIME)
        self.timer.setTimerType(Qt.TimerType.PreciseTimer)
        self.timer.timeout.connect(self._ask)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMouseTracking(True)
        self.setMinimumSize(160, 120)

    def show_session(self, session, playing=True):
        """Показывать этот процесс; None — показывать нечего."""
        if self.session:
            self.session.frame.disconnect(self._show)
        keep = session is not None and not playing
        self.session, self.playing, self.fps, self.count = session, playing and session is not None, 0, 0
        self.image = self.image if keep else None       # при остановке картинка не мигает чёрным
        self.pressed, self.mouse = set(), None
        if session:
            session.frame.connect(self._show)
            self.clock.start()
            self.timer.start()
            self.wake()
        else:
            self.timer.stop()
        if self.playing:
            self.setFocus()
        self.update()

    def wake(self):
        """Что-то изменилось: нужен свежий кадр."""
        self.busy_until = time.monotonic() + SETTLE

    def _ask(self):
        if not self.session or self.session.waiting or not self.isVisible():
            return
        if self.playing or time.monotonic() < self.busy_until:
            scale = self.devicePixelRatioF()
            self.session.request(width=round(self.width() * scale), height=round(self.height() * scale))

    def _show(self, image):
        self.image = image
        self.count += 1
        if self.clock.elapsed() >= FPS_PERIOD:
            self.fps = round(self.count * 1000 / self.clock.restart())
            self.count = 0
        self.update()

    # --- управление игрой -----------------------------------------------------------
    def _send(self, **extra):
        if self.playing:
            self.session.send(type="input", pressed=sorted(self.pressed), **extra)

    def _press(self, name, down):
        if name and self.playing:
            (self.pressed.add if down else self.pressed.discard)(name)
            self._send()

    def event(self, e):
        # клавиши достаются игре; F5 и сочетания с Ctrl — редактору
        if e.type() == QEvent.Type.ShortcutOverride and self.playing and e.key() != Qt.Key.Key_F5 \
                and not e.modifiers() & Qt.KeyboardModifier.ControlModifier:
            e.accept()
            return True
        return super().event(e)

    def focusNextPrevChild(self, forward):
        return False if self.playing else super().focusNextPrevChild(forward)   # Tab — тоже клавиша игры

    def keyPressEvent(self, e):
        if not e.isAutoRepeat():
            self._press(key_name(e), True)

    def keyReleaseEvent(self, e):
        if not e.isAutoRepeat():
            self._press(key_name(e), False)

    def mousePressEvent(self, e):
        self.setFocus()
        self._press(button_name(e), True)

    def mouseReleaseEvent(self, e):
        self._press(button_name(e), False)

    def mouseMoveEvent(self, e):
        if self.mouse is not None:
            d = e.position() - self.mouse
            self._send(dx=d.x(), dy=d.y())
        self.mouse = e.position()

    def leaveEvent(self, _e):
        self.mouse = None

    def wheelEvent(self, e):
        self._send(wheel=e.angleDelta().y() / 120)

    def focusOutEvent(self, e):
        self.pressed.clear()            # ушли из окна — ничего не залипло
        self._send()
        super().focusOutEvent(e)

    # --- окно ---------------------------------------------------------------------------
    def showEvent(self, e):
        super().showEvent(e)
        self.visibility.emit()

    def hideEvent(self, e):
        super().hideEvent(e)
        self.visibility.emit()

    def resizeEvent(self, e):
        super().resizeEvent(e)
        self.wake()

    def paintEvent(self, _event):
        p = QPainter(self)
        if not self.image:
            p.fillRect(self.rect(), qt.theme_color("crust"))
            p.setPen(qt.text_color("subtext"))
            p.drawText(self.rect(), Qt.AlignmentFlag.AlignCenter, str(tr("play.starting" if self.session else "play.hint")))
            return
        p.drawImage(self.rect(), self.image)
        p.setPen(qt.theme_color("white"))
        corner = self.rect().adjusted(14, 10, -14, -10)
        text = f"{self.fps} FPS" if self.playing else str(tr("play.preview"))
        p.drawText(corner, Qt.AlignmentFlag.AlignTop | Qt.AlignmentFlag.AlignRight, text)
