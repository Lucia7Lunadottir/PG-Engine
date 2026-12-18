"""Окно «Игра»: идущая игра, а пока она стоит — то, что видит камера."""
import time

from PyQt6.QtCore import QElapsedTimer, QEvent, QPoint, QRect, QSize, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QWidget

from ..kit import qt, tr
from ..widgets.keys import button_name, key_name
from . import camera_guides
from .game_keys import GameKeys
from .game_screens import SCREENS, ScreenChoice  # noqa: F401 — SCREENS отсюда берут тесты
from .gizmo_buttons import GameGizmos
from .input_monitor import InputMonitor
from .mute_button import MuteButton
from .mouse_grab import MouseGrab

MAX_FPS = 240
FPS_PERIOD = 500
TYPED = {Qt.Key.Key_Backspace: "Backspace", Qt.Key.Key_Delete: "Delete", Qt.Key.Key_Left: "Left", Qt.Key.Key_Right: "Right", Qt.Key.Key_Home: "Home",
         Qt.Key.Key_End: "End", Qt.Key.Key_Return: "Enter", Qt.Key.Key_Enter: "Enter", Qt.Key.Key_Escape: "Escape"}
SETTLE = 2.0                    # сколько секунд после правки ещё перерисовывать: камера доезжает плавно
FRESH = 5                       # и не меньше стольких кадров: движок мог просыпаться дольше


def mouse_place(view):
    """Мышь в долях картинки; у пойманной мыши места нет."""
    area = view.area()
    if view.mouse is None or view.grab_mouse.active or not area.width() or not area.height():
        return {}
    return {"x": (view.mouse.x() - area.x()) / area.width(), "y": (view.mouse.y() - area.y()) / area.height()}
from .frame_truth import FrameTruth

class GameView(QWidget):
    """Вкладка «Игра». Кадры присылает движок (session.frame), окно их только показывает; клавиши и мышь,
    пока игра идёт, уходят в игру сообщением input — как Game View в Unity."""
    section = "scene"
    visibility = pyqtSignal()

    def __init__(self):
        super().__init__()
        self.session = None
        self.playing = False
        self.image = None
        self.fps = 0
        self.count = 0
        self.truth = FrameTruth()           # сколько кадров пришло и сколько нарисовано на самом деле: pgctl game_frames
        self.busy_until = 0.0
        self.owed = 0                   # сколько кадров ещё надо показать после правки
        self.pressed = set()
        self.mouse = None
        self.over_ui = False
        self.cursor_free = False
        self.hero = None
        self.grab_mouse = MouseGrab(self)
        self.camera_shown = lambda: None        # настройки выделенной виртуальной камеры
        self.wants_mouse = lambda: False        # есть ли в игре герой, который смотрит мышью
        self.clock, self.pace, self.timer = QElapsedTimer(), QElapsedTimer(), QTimer(self)
        self.pace.start()
        self.timer.setInterval(1)
        self.timer.setTimerType(Qt.TimerType.PreciseTimer)
        self.timer.timeout.connect(self._ask)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMouseTracking(True)
        self.setMinimumSize(160, 120)
        self.screens = ScreenChoice(self, self.use_screen)
        self.screens.move(10, 10)
        self.monitor = InputMonitor(self)
        self.monitor.move(self.screens.sizeHint().width() + 28, 10)
        self.mute = MuteButton(self)
        self.mute.move(self.screens.sizeHint().width() + 76, 10)
        self.gizmos = GameGizmos(self)
        self.gizmos.move(self.screens.sizeHint().width() + 124, 10)
        self.keys = GameKeys(self)          # щёлкнули в игру — клавиши её, куда бы ни ушёл фокус

    def show_session(self, session, playing=True):
        """Показывать этот процесс; None — показывать нечего."""
        if self.session:
            self.session.frame.disconnect(self._show)
            self.session.cursor.disconnect(self._cursor)
            self.over_ui = self.cursor_free = False
            self.hero = None
        keep = session is not None and not playing
        self.session = session
        self.playing = playing and session is not None
        self.fps = 0
        self.count = 0
        self.image = self.image if keep else None       # при остановке картинка не мигает чёрным
        self.pressed = set()
        self.mouse = None
        self.monitor.use(session if self.playing else None)
        self.mute.use(session if self.playing else None)
        self.grab_mouse.stop()
        if session:
            session.frame.connect(self._show)
            session.cursor.connect(self._cursor)
            self.clock.start()
            self.timer.start()
            self.wake()
        else:
            self.timer.stop()
        if self.playing:
            self.setFocus()
        self.update()

    def use_size(self, width, height):
        """Игра выбрала разрешение в своём меню настроек."""
        self.screens.use_size(width, height)
        self.wake()
        self.update()

    def use_screen(self, name):
        """Разрешение, в котором рисуется игра."""
        self.screens.use(name)
        self.wake()
        self.update()

    def area(self):
        """Где на виджете картинка: пропорции не искажаются, по краям поля."""
        if not self.screens.size:
            return self.rect()
        size = QSize(*self.screens.size).scaled(self.size(), Qt.AspectRatioMode.KeepAspectRatio)
        area = QRect(QPoint(0, 0), size)
        area.moveCenter(self.rect().center())
        return area

    def wake(self):
        """Что-то изменилось: нужен свежий кадр."""
        self.busy_until = time.monotonic() + SETTLE
        self.owed = FRESH

    def _ask(self):
        """Попросить у движка следующий кадр: пока игра идёт, или недавно что-то поменялось, или кадр задолжали."""
        if not self.session or self.session.waiting or not self.isVisible():
            return
        screen = self.screen()
        shown = round(screen.refreshRate()) if screen and screen.refreshRate() > 1 else MAX_FPS
        # не чаще, чем экран показывает: лишние кадры никто не увидит, а слабый ноутбук на них тратит силы, нужные для вывода
        rate = 1 if self.window().isMinimized() else min(MAX_FPS, shown)        # свёрнут — изредка, только чтобы мир шагал
        wanted = self.playing or self.owed > 0 or time.monotonic() < self.busy_until
        if wanted and self.pace.elapsed() >= 1000 // rate:
            self.pace.restart()
            scale = self.devicePixelRatioF()
            width, height = self.screens.size or (round(self.width() * scale), round(self.height() * scale))
            area = self.area()
            shown = [max(16, round(area.width() * scale)), max(16, round(area.height() * scale))]
            # рисовать в w×h, а прислать — размером с окно на экране; gizmos — показывать ли Debug.DrawLine и Gizmos из кода игры
            self.session.request(width=width, height=height, shown=shown, gizmos=self.gizmos.isChecked())

    def _show(self, image):
        """Пришёл кадр: показать и пересчитать FPS в углу."""
        self.truth.received()
        self.image = image
        self.owed -= 1
        self.count += 1
        if self.clock.elapsed() >= FPS_PERIOD:
            self.fps = round(self.count * 1000 / self.clock.restart())
            self.count = 0
        self.update()
        self._ask()             # пока мы показываем этот кадр, движок уже рисует следующий

    # --- управление игрой -----------------------------------------------------------
    def _send(self, **extra):
        """Сказать игре, что нажато сейчас и где мышь (только пока игра идёт)."""
        if self.playing:
            self.session.send(type="input", pressed=sorted(self.pressed), **mouse_place(self), **extra)

    def _press(self, name, down):
        """Клавиша или кнопка мыши нажата или отпущена — запомнить и сказать игре."""
        if name and self.playing:
            (self.pressed.add if down else self.pressed.discard)(name)
            self._send()

    def event(self, qt_event):
        """Пока игра идёт, клавиши — игре, а не меню редактора; F5 и сочетания с Ctrl остаются редактору."""
        # клавиши достаются игре; F5 и сочетания с Ctrl — редактору
        if qt_event.type() == QEvent.Type.ShortcutOverride and self.playing and qt_event.key() != Qt.Key.Key_F5 \
                and not qt_event.modifiers() & Qt.KeyboardModifier.ControlModifier:
            qt_event.accept()
            return True
        return super().event(qt_event)

    def focusNextPrevChild(self, forward):
        """Tab, пока игра идёт, — клавиша игры, а не переход к следующему полю."""
        return False if self.playing else super().focusNextPrevChild(forward)   # Tab — тоже клавиша игры

    def owns_keys(self):
        """Забирает ли окно клавиши себе (пока игра идёт)."""
        return self.playing

    def keyPressEvent(self, event):
        """Клавиша нажата: Escape отпускает пойманную мышь; остальное — игре (повторы при зажатой клавише не считаются)."""
        if event.key() == Qt.Key.Key_Escape:
            self.grab_mouse.stop()
            self.update()
        if not event.isAutoRepeat():
            self._press(key_name(event), True)
        # для полей ввода: здесь повторы при удержании нужны
        if event.key() in TYPED:
            self._send(typed=[TYPED[event.key()]])
        elif event.text().isprintable() and event.text():
            self._send(text=event.text())

    def keyReleaseEvent(self, event):
        """Клавиша отпущена — игре."""
        if not event.isAutoRepeat():
            self._press(key_name(event), False)

    def _cursor(self, message):
        """Игра рассказала: мышь над кнопкой или открыто меню."""
        was = self.cursor_free
        self.over_ui = message["over"]
        self.cursor_free = message["free"]
        self.hero = message.get("hero")
        if self.cursor_free:
            self.grab_mouse.stop()
        elif was and self.hero and self.hasFocus():
            self.grab_mouse.start()             # меню закрылось, а герой есть: мышь снова его, как в собранной игре (её 11.12)
        self.update()

    def mousePressEvent(self, event):
        """Щёлкнули в окно игры: фокус сюда; если герой смотрит мышью — поймать мышь, как в собранной игре."""
        self.mouse = event.position()
        self.setFocus()
        # есть ли герой, который смотрит мышью: игра знает точно (могла сменить сцену); пока не сказала — по сцене в редакторе
        hero = self.hero if self.hero is not None else self.wants_mouse()
        if self.playing and not self.grab_mouse.active and hero and not self.over_ui and not self.cursor_free:
            self.grab_mouse.start()             # первый щелчок только берёт мышь
            return
        self._press(button_name(event), True)

    def mouseReleaseEvent(self, event):
        """Кнопка мыши отпущена — игре."""
        self._press(button_name(event), False)

    def mouseMoveEvent(self, event):
        """Мышь двигается: сдвиг — игре (у пойманной мыши — сдвиг, а не место)."""
        old, self.mouse = self.mouse, event.position()
        point = self.grab_mouse.moved(event.position()) if self.grab_mouse.active else event.position() - (old or event.position())
        self._send(dx=point.x(), dy=point.y())

    def leaveEvent(self, _e):
        """Мышь ушла из окна — игре: мыши над ней больше нет."""
        self.mouse = None
        self._send()

    def wheelEvent(self, event):
        """Колесо — игре."""
        self._send(wheel=event.angleDelta().y() / 120)

    def focusOutEvent(self, event):
        """Ушли из окна — отпустить мышь и все клавиши, чтобы ничего не залипло."""
        self.grab_mouse.stop()
        self.pressed.clear()            # ушли из окна — ничего не залипло
        self._send()
        super().focusOutEvent(event)

    # --- окно ---------------------------------------------------------------------------
    def showEvent(self, event):
        """Окно показали — сказать: когда игра стоит, включится вид из камеры (app/play.py, _update_preview)."""
        super().showEvent(event)
        self.visibility.emit()

    def hideEvent(self, event):
        """Окно спрятали — сказать: вид из камеры выключится, он нужен, только пока его видно."""
        super().hideEvent(event)
        self.visibility.emit()

    def resizeEvent(self, event):
        """Поменялся размер — попросить кадр нового размера."""
        super().resizeEvent(event)
        self.wake()

    def paintEvent(self, _event):
        """Нарисовать кадр игры (или подсказку, пока кадра нет) и FPS."""
        self.truth.painted()
        painter = QPainter(self)
        if not self.image:
            painter.fillRect(self.rect(), qt.theme_color("crust"))
            painter.setPen(qt.text_color("subtext"))
            painter.drawText(self.rect(), Qt.AlignmentFlag.AlignCenter, str(tr("play.starting" if self.session else "play.hint")))
            return
        area = self.area()
        if area != self.rect():
            painter.fillRect(self.rect(), qt.theme_color("crust"))
        painter.setRenderHint(QPainter.RenderHint.SmoothPixmapTransform)
        painter.drawImage(area, self.image)
        if self.gizmos.isChecked() and (camera := self.camera_shown()):
            camera_guides.paint(painter, area, camera)
        painter.setPen(qt.theme_color("white"))
        corner = area.adjusted(14, 10, -14, -10)
        # разрешение, в котором рисует игра; присылают уменьшенную до окна копию (её 16.12: «надеюсь, рендерится в Full HD»)
        drawn = self.screens.size or (round(self.width() * self.devicePixelRatioF()), round(self.height() * self.devicePixelRatioF()))
        text = f"{drawn[0]}×{drawn[1]}   {self.fps} FPS" if self.playing else str(tr("play.preview"))
        painter.drawText(corner, Qt.AlignmentFlag.AlignTop | Qt.AlignmentFlag.AlignRight, text)
        self.monitor.paint(painter, area)
        if self.playing and self.wants_mouse():
            hint = tr("play.mouse_free" if self.grab_mouse.active else "play.mouse_take")
            painter.drawText(corner, Qt.AlignmentFlag.AlignBottom | Qt.AlignmentFlag.AlignHCenter, str(hint))
