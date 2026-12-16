"""Связывает окно «Профайлер» (оно на C#: engine/src/PG.Editor/Profiling) с идущей игрой: просит у движка отчёты, пока
окно видно, и копит их для окна. Что означают числа и как их показать — решает окно. Команда для окна — profiler_reports
(app/remote_profiler.py)."""
from PyQt6.QtCore import QObject, QTimer, pyqtSignal

from .window_place import WindowPlace

KEPT = 20                   # столько отчётов ждут окно; больше — старые выбрасываются (окно не открыто или не успевает)


class ProfilerLink(QObject):
    changed = pyqtSignal()              # пришёл отчёт или игра запустилась заново: окну — спросить

    def __init__(self):
        super().__init__()
        self.session = None
        self.seen = False               # вкладку «Профайлер» видно: только тогда движок считает
        self.run = 0                    # номер запуска игры: сменился — окно начинает с чистого листа
        self.waiting = []               # отчёты движка, которые окно ещё не забрало
        self.recent = []                # последние отчёты для пульта: окно их не забирает (замеры без её снимков, 16.12)
        self.host = WindowPlace()

    def watch(self, dock):
        """Вкладка профайлера. isVisible() тут не годится: для Qt видна и вкладка, спрятанная за другой."""
        dock.visibilityChanged.connect(self._turn)

    def use(self, session):
        """Игра запустилась; None — остановилась: последние числа остаются на экране."""
        if session is self.session:
            return
        self.session = session
        if session:
            self.run += 1
            self.waiting.clear()
            self.recent.clear()
            session.profile.connect(self.take)
            session.ready.connect(lambda _device: QTimer.singleShot(0, self._ask))
            self.changed.emit()

    def _ask(self):
        if self.session:
            self.session.send(type="profile", on=self.seen)

    def _turn(self, seen):
        self.seen = seen
        self._ask()

    def take(self, report):
        """Отчёт движка: кадры, части кадра, память."""
        if not report["frames"]:
            return
        self.waiting.append(report)
        del self.waiting[:-KEPT]
        self.recent.append(report)
        del self.recent[:-KEPT]
        self.changed.emit()

    def reports(self):
        """Что накопилось для окна; отданное больше не хранится."""
        waiting, self.waiting = self.waiting, []
        return {"run": self.run, "reports": waiting}
