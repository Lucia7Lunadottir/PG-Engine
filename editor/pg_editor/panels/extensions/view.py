"""Окно расширения на C#: рисует то, что разложил движок интерфейса (тот же, что в игре), и отдаёт ему мышь и клавиши.

Элементы окна — PG.UIElements в процессе расширений; здесь нет своих кнопок и полей: только картинка по списку рисования.
"""
import weakref

from PyQt6 import sip
from PyQt6.QtCore import QElapsedTimer, QMimeData, QRectF, Qt, QTimer, QUrl, pyqtSignal
from PyQt6.QtGui import QDrag, QPainter, QPixmap
from PyQt6.QtWidgets import QApplication, QWidget

from ...core.mime import ENTITY, entity_ids
from .view_keys import WindowKeys, held_keys
from ...kit import qt
from .picture import PagePicture

# клавиши, которые поле ввода понимает без буквы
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
        self.keys = WindowKeys()        # какие клавиши окно берёт себе (view_keys.py)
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
        width, height = self._size()
        self.picture.show_page(draws, width, height)
        if self.fit:
            bottom = max((draw["box"][1] + draw["box"][3] for draw in draws if draw["box"][3] < height - 1), default=0)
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
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        painter.setClipRect(QRectF(self.rect()))
        self.picture.paint(painter, None)
        painter.end()

    def _size(self):
        """Размер, о котором говорим расширению: у окна «по содержимому» высота постоянная FIT_HEIGHT."""
        return self.width(), (FIT_HEIGHT if self.fit else self.height())

    def _tell_size(self):
        """Сказать расширению новый размер (только если поменялся)."""
        width, height = self._size()
        if (width, height) != self.sent and width > 0:
            self.sent = (width, height)
            self.said.emit({"type": "size", "width": width, "height": height})

    def resizeEvent(self, event):
        """Окно поменяло размер — сказать расширению."""
        super().resizeEvent(event)
        self._tell_size()

    # --- мышь и клавиши ------------------------------------------------------------------------------
    def _mouse(self, event, held, middle=False):
        """Сказать, где мышь и нажата ли кнопка (левая; middle — средняя: ею двигают вид кривых); потом ещё немного
        «тикать» — анимации наведения."""
        at = event.position()
        self.said.emit({"type": "mouse", "x": at.x(), "y": at.y(), "held": held, "middle": middle, **held_keys(event)})
        self._settle()

    def _settle(self):
        """После действия посылать tick ещё SETTLE_MS: интерфейс доиграет переходы и успокоится."""
        self.since.restart()
        if not self.ticks.isActive():
            self.ticks.start()

    always = False                  # окно просит такты без остановки (animate): оно что-то играет
    # «Слушать» в окне «Управление»: следующую клавишу или кнопку мыши забирает редактор. capture(событие) -> True — взял.
    # Клавишу надо узнать по её месту на клавиатуре (widgets/keys.py), а окно на C# получает только букву.
    capture = None

    def carry_entities(self, ids):
        """Окно на C# («Иерархия») просит унести объекты в другое окно редактора: обычное перетаскивание Qt с их id.
        Когда его отпустят, окну говорим «кнопку отпустили» — само оно этого уже не увидит."""
        self.carried = list(ids)
        if QApplication.platformName() != "offscreen":      # без экрана (тесты) нести некуда: только запомнить
            drag = QDrag(self)
            data = QMimeData()
            data.setData(ENTITY, ",".join(ids).encode())
            drag.setMimeData(data)
            drag.exec(Qt.DropAction.CopyAction | Qt.DropAction.MoveAction, Qt.DropAction.CopyAction)
        self.said.emit({"type": "mouse", "x": -1, "y": -1, "held": False})

    def carry_files(self, paths, picture=""):
        """Окно на C# («Проект») просит унести файлы в другое окно редактора: обычное перетаскивание Qt с их путями —
        в сцену, в поле «Свойств», в файловый менеджер. Когда его отпустят, окну говорим «кнопку отпустили»."""
        self.carried = list(paths)
        if QApplication.platformName() != "offscreen":      # без экрана (тесты) нести некуда: только запомнить
            drag = QDrag(self)
            data = QMimeData()
            data.setUrls([QUrl.fromLocalFile(path) for path in paths])
            drag.setMimeData(data)
            shown = QPixmap(picture).scaled(48, 48, Qt.AspectRatioMode.KeepAspectRatio, Qt.TransformationMode.SmoothTransformation) if picture else QPixmap()
            if not shown.isNull():
                drag.setPixmap(shown)               # картинка файла у курсора, пока его несут
            drag.exec(Qt.DropAction.CopyAction | Qt.DropAction.MoveAction, Qt.DropAction.CopyAction)
        self.said.emit({"type": "mouse", "x": -1, "y": -1, "held": False})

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
        middle = bool(event.buttons() & Qt.MouseButton.MiddleButton)
        self._mouse(event, middle or bool(event.buttons() & Qt.MouseButton.LeftButton), middle)

    def mousePressEvent(self, event):
        """Нажали — фокус сюда (клавиши тоже ему), левая кнопка — расширению."""
        self.setFocus()
        if self.capture is not None and self.capture(event):
            return
        if event.button() in (Qt.MouseButton.LeftButton, Qt.MouseButton.MiddleButton):
            self._mouse(event, True, event.button() == Qt.MouseButton.MiddleButton)
        elif event.button() == Qt.MouseButton.RightButton:      # правая кнопка — элементу под мышью (ContextClickEvent): его меню
            at = event.position()
            self.said.emit({"type": "context", "x": at.x(), "y": at.y(), **held_keys(event)})
            self._settle()

    def mouseReleaseEvent(self, event):
        """Отпустили левую — расширению."""
        if event.button() in (Qt.MouseButton.LeftButton, Qt.MouseButton.MiddleButton):
            self._mouse(event, False, event.button() == Qt.MouseButton.MiddleButton)

    def leaveEvent(self, _event):
        """Мышь ушла из окна — расширению (наведение снимается)."""
        self.said.emit({"type": "leave"})
        self._settle()

    def wheelEvent(self, event):
        """Колесо — расширению (прокрутка его списков)."""
        at = event.position()
        self.said.emit({"type": "wheel", "x": at.x(), "y": at.y(), "notches": event.angleDelta().y() / 120, **held_keys(event)})
        self._settle()

    def dragEnterEvent(self, event):
        """Над окном тащат объект сцены или файлы — принять."""
        if event.mimeData().hasFormat(ENTITY) or event.mimeData().hasUrls():
            event.acceptProposedAction()

    def dragMoveEvent(self, event):
        """Так же, пока тащат над окном; и окну — где сейчас мышь: папка под ней подсветится (её 10.12: «направить файл
        на папку не вызывает Hover у неё»)."""
        self.dragEnterEvent(event)
        at = event.position()
        self.said.emit({"type": "mouse", "x": at.x(), "y": at.y(), "held": False})

    def dragLeaveEvent(self, _event):
        self.said.emit({"type": "leave"})

    def dropEvent(self, event):
        """Бросили: объекты и файлы — расширению, с местом, куда бросили."""
        mime = event.mimeData()
        at = event.position()
        files = [url.toLocalFile() for url in mime.urls() if url.isLocalFile()]
        self.said.emit({"type": "drop", "x": at.x(), "y": at.y(), "entities": entity_ids(mime) if mime.hasFormat(ENTITY) else [], "files": files})
        event.acceptProposedAction()

    def event(self, event):
        """Окно со своей отменой (Timeline): Ctrl+Z, Ctrl+Shift+Z, Ctrl+D и пробел — ему, а не меню редактора."""
        if event.type() == event.Type.ShortcutOverride and (self.capture is not None or self.keys.takes(event)):
            event.accept()
            return True
        return super().event(event)

    def keyPressEvent(self, event):
        """Клавиши — окну: что именно сказать, решает WindowKeys."""
        if self.capture is not None and self.capture(event):
            return
        if (message := self.keys.message(event)) is not None:
            self.said.emit(message)
        else:
            super().keyPressEvent(event)
