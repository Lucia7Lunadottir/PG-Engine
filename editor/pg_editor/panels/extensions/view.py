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
# после мыши ещё немного кадров: плавные переходы (:hover, transition)
TICK_MS = 33
SETTLE_MS = 400
FIT_HEIGHT = 1600               # дополнение в «Свойствах» раскладывается в высокое окно и берёт свою высоту по содержимому


class ExtensionView(QWidget):
    """Окно одного расширения. Всё, что делают мышью и клавишами, уходит сигналом said (сообщения процессу
    расширений), а картинку он присылает списком рисования — show_draws."""
    said = pyqtSignal(dict)             # сообщение процессу расширений, без имени окна: его добавит хозяин

    def __init__(self, fit=False):
        """fit — высота по содержимому (в «Свойствах»), иначе — всё окно."""
        super().__init__()
        self.fit = fit
        self.picture = PagePicture()
        self.held = False
        self.sent = None
        self.setMouseTracking(True)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setAcceptDrops(True)       # объект из иерархии, файл из «Проекта» — прямо в поле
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
        """Пришёл список рисования: показать; у окна «по содержимому» (fit) — подогнать высоту."""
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
        """Нарисовать картинку окна по списку (тем же рисовальщиком, что вкладка «Интерфейс»)."""
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.setClipRect(QRectF(self.rect()))
        self.picture.paint(p, None)
        p.end()

    def _size(self):
        """Размер, о котором говорим расширению: у окна «по содержимому» высота постоянная FIT_HEIGHT."""
        return self.width(), (FIT_HEIGHT if self.fit else self.height())

    def _tell_size(self):
        """Сказать расширению новый размер (только если поменялся)."""
        w, h = self._size()
        if (w, h) != self.sent and w > 0:
            self.sent = (w, h)
            self.said.emit({"type": "size", "width": w, "height": h})

    def resizeEvent(self, event):
        """Окно поменяло размер — сказать расширению."""
        super().resizeEvent(event)
        self._tell_size()

    # --- мышь и клавиши ------------------------------------------------------------------------------
    def _mouse(self, event, held):
        """Сказать, где мышь и нажата ли левая кнопка; потом ещё немного «тикать» — анимации наведения."""
        at = event.position()
        self.said.emit({"type": "mouse", "x": at.x(), "y": at.y(), "held": held, **self._keys(event)})
        self._settle()

    @staticmethod
    def _keys(event):
        """Зажатые Ctrl, Shift, Alt — окну на C#: события мыши, колеса и клавиш знают о них (ctrlKey, shiftKey, altKey)."""
        held = event.modifiers()
        mods = Qt.KeyboardModifier
        return {"ctrl": bool(held & mods.ControlModifier), "shift": bool(held & mods.ShiftModifier), "alt": bool(held & mods.AltModifier)}

    def _settle(self):
        """После действия посылать tick ещё SETTLE_MS: интерфейс доиграет переходы и успокоится."""
        self.since.restart()
        if not self.ticks.isActive():
            self.ticks.start()

    always = False                  # окно просит такты без остановки (animate): оно что-то играет

    def animate(self, on):
        """Окно само что-то играет (Timeline на «играть»): слать ему такты без остановки; False — снова только после действий."""
        self.always = bool(on)
        if on and not self.ticks.isActive():
            self.ticks.start()

    def _tick(self):
        """Такт: пока не успокоилось — tick расширению, потом таймер стоп."""
        if self.since.elapsed() > SETTLE_MS and not self.always:
            self.ticks.stop()
        else:
            self.said.emit({"type": "tick"})

    def mouseMoveEvent(self, event):
        """Мышь двигается — расширению."""
        self._mouse(event, bool(event.buttons() & Qt.MouseButton.LeftButton))

    def mousePressEvent(self, event):
        """Нажали — фокус сюда (клавиши тоже ему), левая кнопка — расширению."""
        self.setFocus()
        if event.button() == Qt.MouseButton.LeftButton:
            self._mouse(event, True)
        elif event.button() == Qt.MouseButton.RightButton:      # правая кнопка — элементу под мышью (ContextClickEvent): его меню
            at = event.position()
            self.said.emit({"type": "context", "x": at.x(), "y": at.y(), **self._keys(event)})
            self._settle()

    def mouseReleaseEvent(self, event):
        """Отпустили левую — расширению."""
        if event.button() == Qt.MouseButton.LeftButton:
            self._mouse(event, False)

    def leaveEvent(self, _event):
        """Мышь ушла из окна — расширению (наведение снимается)."""
        self.said.emit({"type": "leave"})
        self._settle()

    def wheelEvent(self, event):
        """Колесо — расширению (прокрутка его списков)."""
        at = event.position()
        self.said.emit({"type": "wheel", "x": at.x(), "y": at.y(), "notches": event.angleDelta().y() / 120, **self._keys(event)})
        self._settle()

    def dragEnterEvent(self, event):
        """Над окном тащат объект сцены или файлы — принять."""
        if event.mimeData().hasFormat(ENTITY) or event.mimeData().hasUrls():
            event.acceptProposedAction()

    def dragMoveEvent(self, event):
        """Так же, пока тащат над окном."""
        self.dragEnterEvent(event)

    def dropEvent(self, event):
        """Бросили: объекты и файлы — расширению, с местом, куда бросили."""
        mime = event.mimeData()
        at = event.position()
        files = [u.toLocalFile() for u in mime.urls() if u.isLocalFile()]
        self.said.emit({"type": "drop", "x": at.x(), "y": at.y(), "entities": entity_ids(mime) if mime.hasFormat(ENTITY) else [], "files": files})
        event.acceptProposedAction()

    def event(self, event):
        """Окно со своей отменой (Timeline): Ctrl+Z, Ctrl+Shift+Z, Ctrl+D и пробел — ему, а не меню редактора."""
        if self.own_keys and event.type() == event.Type.ShortcutOverride and self._own_key(event) is not None:
            event.accept()
            return True
        return super().event(event)

    own_keys = False                # окно само слушает Ctrl+Z, Ctrl+D и пробел (ставит тот, кто создал окно)

    @staticmethod
    def _own_key(event):
        """Клавиша, которую окно со своей отменой берёт себе: её имя для окна или None."""
        ctrl = bool(event.modifiers() & Qt.KeyboardModifier.ControlModifier)
        if event.key() == Qt.Key.Key_Space:
            return "Space"
        return {Qt.Key.Key_Z: "z", Qt.Key.Key_D: "d"}.get(event.key()) if ctrl else None

    def keyPressEvent(self, event):
        """Клавиши: особые (стрелки, Enter…) — по имени, буквы — текстом."""
        if self.own_keys and (own := self._own_key(event)) is not None:
            self.said.emit({"type": "key", "key": own, **self._keys(event)})
        elif event.key() in KEYS:
            self.said.emit({"type": "key", "key": KEYS[event.key()], **self._keys(event)})
        elif event.text() and event.text().isprintable():
            self.said.emit({"type": "text", "text": event.text(), **self._keys(event)})
        else:
            super().keyPressEvent(event)
