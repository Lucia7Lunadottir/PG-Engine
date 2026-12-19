"""Края окна для панелей, как в Unity: панель, отпущенная у правого края окна, встаёт колонкой во всю высоту справа,
у нижнего края — строкой во всю ширину снизу (её 20.12: «не могу сделать Свойства снова заполняющими всю вертикаль»).
Пока панель тащат у края, край подсвечен — видно, куда она встанет.

Сам Qt так не умеет: все панели окна живут в одной области (app/center_docks.py), и брошенную панель Qt ставит
рядом с той, что под мышью, — внутрь «Сцены» или «Проекта», а не рядом со всем сразу. Поэтому после того как Qt
поставил панель (или оставил висеть), смотрим, где её отпустили, и если у края — переставляем: addDockWidget
с направлением дописывает панель в конец всей области (QDockAreaLayout::addDockWidget) — колонкой справа или строкой снизу.

Где отпустили, Qt сообщает по-разному:
- X11 и тесты без окна: кнопку мыши отпускают над самой панелью (MouseButtonRelease);
- Wayland: окно не знает своего места на экране, и Qt таскает панель как перетаскивание (drag-and-drop) с данными
  DOCK_DRAG — главное окно получает DragMove и Drop, а отпускания кнопки нет вовсе."""
from PyQt6.QtCore import QEvent, QObject, QRect, Qt, QTimer
from PyQt6.QtWidgets import QFrame, QMainWindow

EDGE = 48                   # насколько близко к краю окна (в точках) надо отпустить панель
SHARE = 4                   # подсветка края — четверть окна
AREA = Qt.DockWidgetArea.LeftDockWidgetArea      # все панели — в одной области (app/center_docks.py)
DOCK_DRAG = "application/x-qt-mainwindowdrag-window"     # так Qt помечает перетаскивание панели (Wayland)
DRAGS = (QEvent.Type.DragEnter, QEvent.Type.DragMove)


class DockEdges(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.watched = set()
        self.dragged = None         # панель, которую взяли мышью последней
        self.pending = {}           # панель -> край: отпустили у края, ждём, когда Qt её поставит
        self.glow = EdgeGlow(window)
        window.installEventFilter(self)         # Wayland: перетаскивание панели приходит окну как DragMove и Drop

    def watch(self, dock):
        """Следить за панелью: её перетащили мышью и отпустили у края — переставить."""
        if dock in self.watched:
            return
        self.watched.add(dock)
        dock.installEventFilter(self)           # нажатие на заголовок, движение и отпускание приходят самой панели
        dock.dockLocationChanged.connect(lambda _area, dock=dock: self.placed(dock))

    # --- где мышь -------------------------------------------------------------------------------------
    def eventFilter(self, watched, event):
        kind = event.type()
        if watched is self.window:
            if kind in DRAGS and self._dock_drag(event):
                self.glow.show_edge(self.edge(event.position().toPoint()))
            elif kind == QEvent.Type.DragLeave:
                self.glow.hide()
            elif kind == QEvent.Type.Drop and self._dock_drag(event):
                self.released(self.dragged or self._floating(), event.position().toPoint())
            return False
        if kind == QEvent.Type.MouseButtonPress:
            self.dragged = watched
        elif kind == QEvent.Type.MouseMove and event.buttons() and watched is self.dragged:
            self.glow.show_edge(self.edge(self._here(event)))
        elif kind == QEvent.Type.MouseButtonRelease and watched is self.dragged:
            self.released(watched, self._here(event))
        return False

    def _here(self, event):
        """Точка мыши в главном окне."""
        return self.window.mapFromGlobal(event.globalPosition().toPoint())

    @staticmethod
    def _dock_drag(event):
        return event.mimeData() is not None and event.mimeData().hasFormat(DOCK_DRAG)

    def _floating(self):
        """Висящая панель, если она одна: её и бросили (взяли не за наш заголовок, а за рамку окна)."""
        floating = [dock for dock in self.watched if dock.isFloating()]
        return floating[0] if len(floating) == 1 else None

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

    # --- отпустили ------------------------------------------------------------------------------------
    def released(self, dock, point):
        """Панель отпустили в точке point. У края — переставить, когда Qt её поставит (или оставит висеть)."""
        self.glow.hide()
        self.dragged = None
        edge = self.edge(point)
        if dock is None or edge is None:
            return
        self.pending[dock] = edge
        QTimer.singleShot(0, lambda: self.left_floating(dock))

    def placed(self, dock):
        """Qt поставил панель: если её отпустили у края — переставить, когда Qt закончит."""
        if dock in self.pending:
            edge = self.pending.pop(dock)
            QTimer.singleShot(0, lambda: self.put(dock, edge))

    def left_floating(self, dock):
        """Qt не нашёл, куда поставить панель у края, и оставил её висеть: поставить самим."""
        if dock in self.pending and dock.isFloating():
            self.put(dock, self.pending.pop(dock))

    def put(self, dock, edge):
        """Панель — колонкой во всю высоту справа или строкой во всю ширину снизу, прежнего размера."""
        size = dock.size()
        self.pending.pop(dock, None)
        self.window.removeDockWidget(dock)
        orientation = Qt.Orientation.Horizontal if edge == "right" else Qt.Orientation.Vertical
        QMainWindow.addDockWidget(self.window, AREA, dock, orientation)
        dock.setFloating(False)                 # висевшую панель addDockWidget сам в окно не возвращает
        dock.show()
        if edge == "right":
            width = min(max(size.width(), 260), self.window.width() // 3)      # висевшее окно бывает во весь экран
            self.window.resizeDocks([dock], [width], Qt.Orientation.Horizontal)
        else:
            height = min(max(size.height(), 160), self.window.height() // 3)
            self.window.resizeDocks([dock], [height], Qt.Orientation.Vertical)


class EdgeGlow(QFrame):
    """Подсветка края окна, пока панель тащат у него: куда она встанет — колонкой справа или строкой снизу."""

    def __init__(self, window):
        super().__init__(window)
        self.owner = window
        self.setAttribute(Qt.WidgetAttribute.WA_TransparentForMouseEvents)     # мышь и перетаскивание идут сквозь
        accent = window.palette().highlight().color()
        self.setStyleSheet(f"background: rgba({accent.red()}, {accent.green()}, {accent.blue()}, 70); border: 2px solid {accent.name()}")
        self.hide()

    def show_edge(self, edge):
        if edge is None:
            self.hide()
            return
        top = self.owner.menuBar().geometry().bottom() + 1
        bottom = self.owner.statusBar().geometry().top() if self.owner.statusBar().isVisible() else self.owner.height()
        width = self.owner.width()
        if edge == "right":
            self.setGeometry(QRect(width - width // SHARE, top, width // SHARE, bottom - top))
        else:
            height = (bottom - top) // SHARE
            self.setGeometry(QRect(0, bottom - height, width, height))
        self.raise_()
        self.show()
