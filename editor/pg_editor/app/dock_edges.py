"""Края окна для панелей, как в Unity: панель, отпущенная у правого края окна, встаёт колонкой во всю высоту справа,
у нижнего края — строкой во всю ширину снизу (её 20.12: «не могу сделать Свойства снова заполняющими всю вертикаль»).

Сам Qt так не умеет: все панели окна живут в одной области (app/center_docks.py), и брошенную панель Qt ставит
рядом с той, что под мышью, — внутрь «Сцены» или «Проекта», а не рядом со всем сразу. Поэтому после того как Qt
поставил панель, смотрим, где была мышь, и если у края — переставляем: addDockWidget с направлением дописывает панель
в конец всей области (QDockAreaLayout::addDockWidget), то есть колонкой справа или строкой снизу."""
from PyQt6.QtCore import QEvent, QObject, Qt, QTimer
from PyQt6.QtWidgets import QMainWindow

EDGE = 48                   # насколько близко к краю окна (в точках экрана) надо отпустить панель
AREA = Qt.DockWidgetArea.LeftDockWidgetArea      # все панели — в одной области (app/center_docks.py)


class DockEdges(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.watched = set()
        self.moved = set()          # панели, которые сейчас тащат: их вынули из окна или Qt уже переставил
        self.pending = {}           # панель -> край: отпустили у края, ждём, когда Qt её поставит

    def watch(self, dock):
        """Следить за панелью: её перетащили мышью и отпустили у края — переставить."""
        if dock in self.watched:
            return
        self.watched.add(dock)
        dock.installEventFilter(self)           # отпускание кнопки при перетаскивании приходит самой панели
        dock.topLevelChanged.connect(lambda _floating, dock=dock: self.moved.add(dock))
        dock.dockLocationChanged.connect(lambda _area, dock=dock: self.placed(dock))

    def eventFilter(self, watched, event):
        """Отпустили кнопку над панелью, которую тащили: когда Qt её поставит (или оставит висеть), проверить край."""
        if event.type() == QEvent.Type.MouseButtonRelease and watched in self.moved:
            self.moved.discard(watched)
            point = self.window.mapFromGlobal(event.globalPosition().toPoint())
            edge = self.edge(point)
            if edge is not None:
                self.pending[watched] = edge
                QTimer.singleShot(0, lambda dock=watched: self.left_floating(dock))
        return False

    def placed(self, dock):
        """Qt поставил панель: если её отпустили у края — переставить, когда Qt закончит; иначе она ещё в пути."""
        if dock in self.pending:
            edge = self.pending.pop(dock)
            QTimer.singleShot(0, lambda: self.put(dock, edge))
        else:
            self.moved.add(dock)

    def left_floating(self, dock):
        """Qt не нашёл, куда поставить панель у края, и оставил её висеть: поставить самим."""
        if dock in self.pending and dock.isFloating():
            self.put(dock, self.pending.pop(dock))

    def edge(self, point):
        """У какого края окна точка: "right", "bottom" или None."""
        inside = self.window.rect()
        if not inside.contains(point):
            return None
        if inside.right() - point.x() <= EDGE:
            return "right"
        if inside.bottom() - point.y() <= EDGE:
            return "bottom"
        return None

    def put(self, dock, edge):
        """Панель — колонкой во всю высоту справа или строкой во всю ширину снизу, прежнего размера."""
        size = dock.size()
        self.window.removeDockWidget(dock)
        orientation = Qt.Orientation.Horizontal if edge == "right" else Qt.Orientation.Vertical
        QMainWindow.addDockWidget(self.window, AREA, dock, orientation)
        dock.setFloating(False)                 # висевшую панель addDockWidget сам в окно не возвращает
        dock.show()
        self.moved.discard(dock)                # это перестановка, а не новое перетаскивание
        self.pending.pop(dock, None)
        if edge == "right":
            width = min(max(size.width(), 260), self.window.width() // 3)      # висевшее окно бывает во весь экран
            self.window.resizeDocks([dock], [width], Qt.Orientation.Horizontal)
        else:
            height = min(max(size.height(), 160), self.window.height() // 3)
            self.window.resizeDocks([dock], [height], Qt.Orientation.Vertical)
