"""Профайлер: сколько времени уходит на кадр, на что именно, и сколько занято памяти. Считает, только пока его видно."""
from collections import deque

from PyQt6.QtCore import QEvent, QPointF, QRectF, Qt, QTimer
from PyQt6.QtGui import QPainter, QPen, QPolygonF
from PyQt6.QtWidgets import QDockWidget, QHBoxLayout, QHeaderView, QLabel, QPushButton, QSizePolicy, QTreeWidget, QTreeWidgetItem, QVBoxLayout, QWidget

from ...kit import call, qt, tr

HISTORY = 400                   # столько последних кадров на графике
# мс: 60 и 30 кадров в секунду
GOOD = 1000 / 60
BAD = 1000 / 30
KNOWN = ("input", "objects", "physics", "navigation", "animation", "placing", "cameras", "sound", "culling", "draw", "gpu")
MEGABYTE = 1 << 20
# части видеокарты (engine/src/PG.Rendering/GpuParts.cs); total — весь её кадр
GPU = "gpu/"
GPU_TOTAL = "gpu/total"
REST = "gpu/rest"                         # видеокарта: всё, что не разобрано по частям
WAIT = "gpu"                              # процессор ждёт видеокарту и отдаёт кадр: это не его работа


def verdict(parts):
    """(видеокарта, процессор, во что упирается кадр) в мс; None — замеров видеокарты ещё нет."""
    if GPU_TOTAL not in parts:
        return None
    gpu = parts[GPU_TOTAL][0]
    cpu = sum(average for name, (average, _worst) in parts.items() if not name.startswith(GPU) and name != WAIT)
    side = "gpu" if gpu > cpu * 1.1 else "cpu" if cpu > gpu * 1.1 else "both"
    return gpu, cpu, side


class FrameGraph(QWidget):
    """Каждый кадр — столбик. Линии — 60 и 30 кадров в секунду."""
    def __init__(self):
        super().__init__()
        self.frames = deque(maxlen=HISTORY)
        self.setMinimumHeight(90)

    def paintEvent(self, _event):
        p = QPainter(self)
        w = self.width()
        h = self.height()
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
        self.session = None
        self.graph = FrameGraph()
        self.rows = {}
        self.paused = False
        self.seen = False
        self.head = QLabel()
        self.memory = QLabel()
        self.table = QTreeWidget()
        self.memory.setWordWrap(True)
        # длинные имена типов («Кто сорит») не переносятся: без этого строка растягивала всё окно (её 14.12)
        self.memory.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Preferred)
        self.freeze = QPushButton()
        self.freeze.setCheckable(True)
        call(self.freeze.setText, tr("profiler.freeze"))
        self.freeze.toggled.connect(lambda on: setattr(self, "paused", on))
        self.table.setRootIsDecorated(True)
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
        head = str(tr("profiler.head", f"{average:.1f}", f"{1000 / max(average, .01):.0f}", f"{max(report['frames']):.1f}"))
        if found := verdict(report["parts"]):
            head += "\n" + str(tr("profiler.bound", f"{found[0]:.1f}", f"{found[1]:.1f}", tr(f"profiler.bound_{found[2]}")))
        self.head.setText(head)
        self._fill(report["parts"])
        self.memory.setText(str(tr("profiler.memory", f"{report['memory'] / MEGABYTE:.0f}", f"{report['heap'] / MEGABYTE:.0f}", f"{report['garbage'] / 1024:.1f}",
                                   " / ".join(map(str, report["collections"])), f"{(report['buffers'] + report['textures']) / MEGABYTE:.0f}",
                                   report["draws"], f"{report['triangles']:,}".replace(",", " "), report["objects"])))
        self.memory.setText(self.memory.text() + garbage_line(report.get("garbage_types", [])))

    def _fill(self, parts):
        """Самое долгое — сверху. Строки не создаются заново, чтобы выделение не сбивалось."""
        parts = with_rest(parts)
        for name in sorted(parts, key=lambda name: name.count("/")):         # сначала «непрозрачное», потом модели внутри него
            if name != GPU_TOTAL:                                            # он в заголовке: внутри него вся видеокарта
                self._row(name).show(*parts[name])
        for name in self.rows.keys() - parts.keys():
            self.rows[name].show(0, 0)
        self.table.sortItems(1, Qt.SortOrder.DescendingOrder)

    def _row(self, name):
        if name in self.rows:
            return self.rows[name]
        row = self.rows[name] = _Row([_title(name)])
        for column in (1, 2):
            row.setTextAlignment(column, Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter)
        if name.count("/") > 1:                                              # «gpu/opaque/Pine»: внутри строки «непрозрачное»
            self._row(name.rsplit("/", 1)[0]).addChild(row)
        else:
            self.table.addTopLevelItem(row)
        return row


def with_rest(parts):
    """Видеокарта целиком минус названные части — строкой «остальное»: список сходится с заголовком."""
    if GPU_TOTAL not in parts:
        return parts
    named = [v for name, v in parts.items() if name.startswith(GPU) and name.count("/") == 1 and name != GPU_TOTAL]
    rest = parts[GPU_TOTAL][0] - sum(average for average, _worst in named)
    return {**parts, REST: [rest, rest]} if rest > .05 else parts


def _title(name):
    if name.count("/") > 1:
        own = name.rsplit("/", 1)[1]
        return str(tr(f"profiler.model_{own}")) if own in ("land", "other") else own
    if name.startswith(GPU):
        return str(tr("profiler.on_gpu", tr(f"profiler.gpu_{name[len(GPU):]}")))
    return str(tr(f"profiler.{name}")) if name in KNOWN else name


class _Row(QTreeWidgetItem):
    value = 0.0

    def show(self, average, worst):
        self.value = round(average, 2)
        for column, ms in ((1, average), (2, worst)):
            self.setText(column, f"{ms:.2f}")
            self.setForeground(column, qt.theme_color("red" if ms > GOOD else "yellow" if ms > GOOD / 3 else "text"))

    def __lt__(self, other):
        return self.value < other.value


def garbage_line(types):
    """«Кто сорит»: самые сорящие типы с прошлого отчёта (движок: GarbageTypes.cs). Пусто — строки нет."""
    if not types:
        return ""
    names = ", ".join(f"{name} {kb}" for name, kb in types[:5])
    return "\n" + str(tr("profiler.garbage_types", names))
