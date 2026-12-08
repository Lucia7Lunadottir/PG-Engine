"""Профайлер: сколько времени уходит на кадр, на что именно, и сколько занято памяти. Считает, только пока его видно."""
from collections import deque

from PyQt6.QtCore import QEvent, QPointF, QRectF, Qt, QTimer
from PyQt6.QtGui import QPainter, QPen, QPolygonF
from PyQt6.QtWidgets import QDockWidget, QHBoxLayout, QHeaderView, QLabel, QPushButton, QTreeWidget, QTreeWidgetItem, QVBoxLayout, QWidget

from ...kit import call, qt, tr

HISTORY = 400                   # столько последних кадров на графике
GOOD, BAD = 1000 / 60, 1000 / 30        # мс: 60 и 30 кадров в секунду
KNOWN = ("input", "objects", "physics", "navigation", "animation", "placing", "cameras", "sound", "culling", "draw", "gpu")
MEGABYTE = 1 << 20


class FrameGraph(QWidget):
    """Каждый кадр — столбик. Линии — 60 и 30 кадров в секунду."""
    def __init__(self):
        super().__init__()
        self.frames = deque(maxlen=HISTORY)
        self.setMinimumHeight(90)

    def paintEvent(self, _event):
        p, w, h = QPainter(self), self.width(), self.height()
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        top = max(BAD * 1.2, min(max(self.frames, default=0) * 1.1, 200))
        points = [QPointF(w - (len(self.frames) - n) * w / HISTORY, h - min(ms, top) / top * h) for n, ms in enumerate(self.frames)]
        if points:
            area = QPolygonF([QPointF(points[0].x(), h), *points, QPointF(points[-1].x(), h)])
            color = qt.theme_color("accent")
            p.setPen(QPen(color, 1.5))
            p.drawPolyline(QPolygonF(points))
            color.setAlpha(60)
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(color)
            p.drawPolygon(area)
        for ms, name in ((GOOD, "60"), (BAD, "30")):
            y = h - ms / top * h
            p.setPen(QPen(qt.theme_color("subtext"), 1, Qt.PenStyle.DashLine))
            p.drawLine(QPointF(0, y), QPointF(w, y))
            p.drawText(QRectF(6, y - 20, 60, 18), Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignBottom, name)


class ProfilerPanel(QWidget):
    def __init__(self):
        super().__init__()
        self.session, self.graph, self.rows, self.paused = None, FrameGraph(), {}, False
        self.seen = False
        self.head, self.memory, self.table = QLabel(), QLabel(), QTreeWidget()
        self.memory.setWordWrap(True)
        self.freeze = QPushButton()
        self.freeze.setCheckable(True)
        call(self.freeze.setText, tr("profiler.freeze"))
        self.freeze.toggled.connect(lambda on: setattr(self, "paused", on))
        self.table.setRootIsDecorated(False)
        self.table.setAlternatingRowColors(True)
        self.table.setColumnCount(3)
        for n, key in enumerate(("profiler.part", "profiler.average", "profiler.worst")):
            call(lambda text, n=n: self.table.headerItem().setText(n, str(text)), tr(key))
        self.table.header().setSectionResizeMode(0, QHeaderView.ResizeMode.Stretch)
        self.table.header().setStretchLastSection(False)
        top = QHBoxLayout()
        top.addWidget(self.head, 1)
        top.addWidget(self.freeze)
        column = QVBoxLayout(self)
        column.setSpacing(8)
        column.addLayout(top)
        column.addWidget(self.graph, 1)
        column.addWidget(self.table, 2)
        column.addWidget(self.memory)
        self._clear()

    def use(self, session):
        """Игра запустилась; None — остановилась: последние числа остаются на экране."""
        if session is self.session:
            return
        self.session = session
        if session:
            self._clear()
            session.profile.connect(self._show)
            session.ready.connect(lambda _device: QTimer.singleShot(0, self._ask))

    def _clear(self):
        self.graph.frames.clear()
        self.graph.update()
        self.table.clear()
        self.rows = {}
        self.head.setText(str(tr("profiler.start")))
        self.memory.clear()

    def _ask(self):
        if self.session:
            self.session.send(type="profile", on=self.seen)

    def event(self, event):
        # isVisible() тут не годится: для Qt видна и вкладка, спрятанная за другой
        if event.type() == QEvent.Type.ParentChange and isinstance(self.parent(), QDockWidget):
            self.parent().visibilityChanged.connect(self._turn)
        return super().event(event)

    def _turn(self, seen):
        self.seen = seen
        self._ask()

    def _show(self, report):
        if self.paused or not report["frames"]:
            return
        self.graph.frames.extend(report["frames"])
        self.graph.update()
        average = sum(report["frames"]) / len(report["frames"])
        self.head.setText(str(tr("profiler.head", f"{average:.1f}", f"{1000 / max(average, .01):.0f}", f"{max(report['frames']):.1f}")))
        self._fill(report["parts"])
        self.memory.setText(str(tr("profiler.memory", f"{report['memory'] / MEGABYTE:.0f}", f"{report['heap'] / MEGABYTE:.0f}", f"{report['garbage'] / 1024:.1f}",
                                   " / ".join(map(str, report["collections"])), f"{(report['buffers'] + report['textures']) / MEGABYTE:.0f}",
                                   report["draws"], f"{report['triangles']:,}".replace(",", " "), report["objects"])))

    def _fill(self, parts):
        """Самое долгое — сверху. Строки не создаются заново, чтобы выделение не сбивалось."""
        for name, (average, worst) in parts.items():
            row = self.rows.get(name)
            if row is None:
                row = self.rows[name] = _Row([str(tr(f"profiler.{name}")) if name in KNOWN else name])
                for column in (1, 2):
                    row.setTextAlignment(column, Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter)
                self.table.addTopLevelItem(row)
            row.show(average, worst)
        for name in self.rows.keys() - parts.keys():
            self.rows[name].show(0, 0)
        self.table.sortItems(1, Qt.SortOrder.DescendingOrder)


class _Row(QTreeWidgetItem):
    value = 0.0

    def show(self, average, worst):
        self.value = round(average, 2)
        for column, ms in ((1, average), (2, worst)):
            self.setText(column, f"{ms:.2f}")
            self.setForeground(column, qt.theme_color("red" if ms > GOOD else "yellow" if ms > GOOD / 3 else "text"))

    def __lt__(self, other):
        return self.value < other.value
