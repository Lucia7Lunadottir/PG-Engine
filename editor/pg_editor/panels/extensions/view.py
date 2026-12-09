"""Окно расширения на C#: рисует то, что разложил движок интерфейса (тот же, что в игре), и отдаёт ему мышь и клавиши.

Элементы окна — PG.UIElements в процессе расширений; здесь нет своих кнопок и полей: только картинка по списку рисования.
"""
import weakref

from PyQt6 import sip
from PyQt6.QtCore import QElapsedTimer, QRectF, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QWidget

from ...core.mime import ENTITY, entity_ids
from ...kit import qt
from ..page_designer.picture import PagePicture

# клавиши, которые поле ввода понимает без буквы
KEYS = {Qt.Key.Key_Left: "Left", Qt.Key.Key_Right: "Right", Qt.Key.Key_Home: "Home", Qt.Key.Key_End: "End", Qt.Key.Key_Backspace: "Backspace",
        Qt.Key.Key_Delete: "Delete", Qt.Key.Key_Return: "Enter", Qt.Key.Key_Enter: "Enter", Qt.Key.Key_Escape: "Escape",
        Qt.Key.Key_Up: "Up", Qt.Key.Key_Down: "Down"}
# переменные CSS окна (PG.Editor/EditorStyle.cs) -> цвета темы редактора
THEME = {"text": "text", "dim": "subtext", "field": "crust", "button": "mantle", "accent": "accent", "back": "base"}
TICK_MS, SETTLE_MS = 33, 400     # после мыши ещё немного кадров: плавные переходы (:hover, transition)
FIT_HEIGHT = 1600               # дополнение в «Свойствах» раскладывается в высокое окно и берёт свою высоту по содержимому


class ExtensionView(QWidget):
    said = pyqtSignal(dict)             # сообщение процессу расширений, без имени окна: его добавит хозяин

    def __init__(self, fit=False):
        """fit — высота по содержимому (в «Свойствах»), иначе — всё окно."""
        super().__init__()
        self.fit, self.picture, self.held, self.sent = fit, PagePicture(), False, None
        self.setMouseTracking(True)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setAcceptDrops(True)       # объект из иерархии, файл из «Проекта» — прямо в поле, как в Unity
        self.setMinimumHeight(40 if fit else 120)
        self.ticks, self.since = QTimer(self), QElapsedTimer()
        self.ticks.setInterval(TICK_MS)
        self.ticks.timeout.connect(self._tick)
        ref = weakref.ref(self)

        def recolor(_theme):            # сменили тему (персонажа Equestria OS) — окно перекрашивается сразу, как иконки
            alive = ref()
            if alive is not None and not sip.isdeleted(alive):
                alive.send_theme()
        qt.on_theme_change(recolor)

    # --- что прислали --------------------------------------------------------------------------------
    def show_draws(self, draws):
        w, h = self._size()
        self.picture.show_page(draws, w, h)
        if self.fit:
            bottom = max((d["box"][1] + d["box"][3] for d in draws if d["box"][3] < h - 1), default=0)
            self.setFixedHeight(int(bottom) + 6)
        self.update()

    def start(self):
        """Окно показали (или процесс окон перезапустился — он размера ещё не знает): цвета темы и размер."""
        self.sent = None
        self.send_theme()
        self._tell_size()

    def send_theme(self):
        """Цвета темы редактора — в переменные CSS окна (--text, --accent…)."""
        self.said.emit({"type": "theme", "colors": {css: qt.theme_color(name).name() for css, name in THEME.items()}})

    # --- рисовать ------------------------------------------------------------------------------------
    def paintEvent(self, _event):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.setClipRect(QRectF(self.rect()))
        self.picture.paint(p, None)
        p.end()

    def _size(self):
        return self.width(), (FIT_HEIGHT if self.fit else self.height())

    def _tell_size(self):
        w, h = self._size()
        if (w, h) != self.sent and w > 0:
            self.sent = (w, h)
            self.said.emit({"type": "size", "width": w, "height": h})

    def resizeEvent(self, event):
        super().resizeEvent(event)
        self._tell_size()

    # --- мышь и клавиши ------------------------------------------------------------------------------
    def _mouse(self, event, held):
        at = event.position()
        self.said.emit({"type": "mouse", "x": at.x(), "y": at.y(), "held": held})
        self._settle()

    def _settle(self):
        self.since.restart()
        if not self.ticks.isActive():
            self.ticks.start()

    def _tick(self):
        if self.since.elapsed() > SETTLE_MS:
            self.ticks.stop()
        else:
            self.said.emit({"type": "tick"})

    def mouseMoveEvent(self, event):
        self._mouse(event, bool(event.buttons() & Qt.MouseButton.LeftButton))

    def mousePressEvent(self, event):
        self.setFocus()
        if event.button() == Qt.MouseButton.LeftButton:
            self._mouse(event, True)

    def mouseReleaseEvent(self, event):
        if event.button() == Qt.MouseButton.LeftButton:
            self._mouse(event, False)

    def leaveEvent(self, _event):
        self.said.emit({"type": "leave"})
        self._settle()

    def wheelEvent(self, event):
        at = event.position()
        self.said.emit({"type": "wheel", "x": at.x(), "y": at.y(), "notches": event.angleDelta().y() / 120})

    def dragEnterEvent(self, event):
        if event.mimeData().hasFormat(ENTITY) or event.mimeData().hasUrls():
            event.acceptProposedAction()

    def dragMoveEvent(self, event):
        self.dragEnterEvent(event)

    def dropEvent(self, event):
        mime, at = event.mimeData(), event.position()
        files = [u.toLocalFile() for u in mime.urls() if u.isLocalFile()]
        self.said.emit({"type": "drop", "x": at.x(), "y": at.y(), "entities": entity_ids(mime) if mime.hasFormat(ENTITY) else [], "files": files})
        event.acceptProposedAction()

    def keyPressEvent(self, event):
        if event.key() in KEYS:
            self.said.emit({"type": "key", "key": KEYS[event.key()]})
        elif event.text() and event.text().isprintable():
            self.said.emit({"type": "text", "text": event.text()})
        else:
            super().keyPressEvent(event)
