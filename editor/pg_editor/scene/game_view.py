"""Вкладка «Игра»: картинка запущенной игры."""
from PyQt6.QtCore import QElapsedTimer, Qt, QTimer
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QWidget

from ..kit import qt, tr

FRAME_TIME = 8                  # мс между просьбами о кадре: не больше ~120 кадров в секунду
FPS_PERIOD = 500


class GameView(QWidget):
    section = "scene"

    def __init__(self):
        super().__init__()
        self.session, self.image, self.fps, self.count = None, None, 0, 0
        self.clock, self.timer = QElapsedTimer(), QTimer(self)
        self.timer.setInterval(FRAME_TIME)
        self.timer.setTimerType(Qt.TimerType.PreciseTimer)
        self.timer.timeout.connect(self._ask)

    def show_session(self, session):
        """Показывать эту игру; None — игра закончилась."""
        self.session, self.image, self.fps, self.count = session, None, 0, 0
        if session:
            session.frame.connect(self._show)
            self.clock.start()
            self.timer.start()
        else:
            self.timer.stop()
        self.update()

    def _ask(self):
        if self.session and not self.session.waiting:
            scale = self.devicePixelRatioF()
            self.session.request(width=round(self.width() * scale), height=round(self.height() * scale))

    def _show(self, image):
        self.image = image
        self.count += 1
        if self.clock.elapsed() >= FPS_PERIOD:
            self.fps = round(self.count * 1000 / self.clock.restart())
            self.count = 0
        self.update()

    def paintEvent(self, _event):
        p = QPainter(self)
        if self.image:
            p.drawImage(self.rect(), self.image)
            p.setPen(qt.theme_color("white"))
            p.drawText(self.rect().adjusted(14, 10, -14, -10), Qt.AlignmentFlag.AlignTop | Qt.AlignmentFlag.AlignRight, f"{self.fps} FPS")
        else:
            p.fillRect(self.rect(), qt.theme_color("crust"))
            p.setPen(qt.text_color("subtext"))
            p.drawText(self.rect(), Qt.AlignmentFlag.AlignCenter, str(tr("play.starting" if self.session else "play.hint")))
