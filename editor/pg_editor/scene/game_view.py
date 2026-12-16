"""Окно «Игра»: идущая игра, а пока она стоит — то, что видит камера."""
import time

from PyQt6.QtCore import QSettings, QElapsedTimer, QEvent, QPoint, QRect, QSize, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QPainter
from PyQt6.QtWidgets import QComboBox, QWidget

from ..kit import call, qt, tr
from ..widgets.keys import button_name, key_name
from . import camera_guides
from .game_keys import GameKeys
from .gizmo_buttons import GameGizmos
from .input_monitor import InputMonitor
from .mute_button import MuteButton
from .mouse_grab import MouseGrab

INACTIVE_FPS = 10                   # редактор не в фокусе: игра идёт, картинка — изредка
MAX_FPS = 240
# название -> (ширина, высота); None — по размеру окна
SCREENS = {"free": None, "Steam Deck 1280×800": (1280, 800), "HD 1280×720": (1280, 720), "Full HD 1920×1080": (1920, 1080),
           "2K 2560×1440": (2560, 1440), "Android 2400×1080": (2400, 1080)}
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
        self.busy_until = 0.0
        self.owed = 0                   # сколько кадров ещё надо показать после правки
        self.pressed = set()
        self.mouse = None
        self.over_ui = False
        self.cursor_free = False
        self.hero = None
        self.screen_size, self.grab_mouse = None, MouseGrab(self)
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
        self.screens = QComboBox(self)
        for name in SCREENS:
            (call(self.screens.addItem, tr("play.free"), name) if name == "free" else self.screens.addItem(name, name))
        self.screens.setFocusPolicy(Qt.FocusPolicy.NoFocus)     # клавиши должны оставаться у игры
        self.screens.move(10, 10)
        self.monitor = InputMonitor(self)
        self.monitor.move(self.screens.sizeHint().width() + 28, 10)
        self.mute = MuteButton(self)
        self.mute.move(self.screens.sizeHint().width() + 76, 10)
        self.gizmos = GameGizmos(self)
        self.gizmos.move(self.screens.sizeHint().width() + 124, 10)
        self.screens.activated.connect(lambda i: self.use_screen(self.screens.itemData(i)))
        # выбранное разрешение помнится между запусками (её 16.12: «заебало не запоминать разрешение, которое я ставила»)
        remembered = QSettings("PG Engine", "Editor").value("game/screen", "free")
        if remembered in SCREENS:
            self.screens.setCurrentIndex(self.screens.findData(remembered))
            self.screen_size = SCREENS[remembered]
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

    def use_screen(self, name):
        """Разрешение, в котором рисуется игра."""
        self.screen_size = SCREENS[name]
        QSettings("PG Engine", "Editor").setValue("game/screen", name)
        self.wake()
        self.update()

    def area(self):
        """Где на виджете картинка: пропорции не искажаются, по краям поля."""
        if not self.screen_size:
            return self.rect()
        size = QSize(*self.screen_size).scaled(self.size(), Qt.AspectRatioMode.KeepAspectRatio)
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
        if (self.playing or self.owed > 0 or time.monotonic() < self.busy_until) and self.pace.elapsed() >= 1000 // self._limit():
            self.pace.restart()
            scale = self.devicePixelRatioF()
            w, h = self.screen_size or (round(self.width() * scale), round(self.height() * scale))
            area = self.area()
            shown = [max(16, round(area.width() * scale)), max(16, round(area.height() * scale))]
            self.session.request(width=w, height=h, shown=shown)      # рисовать в w×h, а прислать — размером с окно на экране

    def _limit(self):
        """Сколько кадров в секунду просить. Редактор не в фокусе (её 16.12: «окно редактора не было активно») — мир идёт,
        но картинку никто не смотрит: 10 кадров. Свёрнут — кадры не нужны совсем, просим редко, только чтобы мир шагал."""
        window = self.window()
        if window.isMinimized():
            return 1
        return MAX_FPS          # по фокусу не урезать: игра с захваченной мышью или в отдельном окне — «не в фокусе» (её 16.12: 8–14 FPS)

    def _show(self, image):
        """Пришёл кадр: показать и пересчитать FPS в углу."""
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

    def event(self, e):
        """Пока игра идёт, клавиши — игре, а не меню редактора; F5 и сочетания с Ctrl остаются редактору."""
        # клавиши достаются игре; F5 и сочетания с Ctrl — редактору
        if e.type() == QEvent.Type.ShortcutOverride and self.playing and e.key() != Qt.Key.Key_F5 \
                and not e.modifiers() & Qt.KeyboardModifier.ControlModifier:
            e.accept()
            return True
        return super().event(e)

    def focusNextPrevChild(self, forward):
        """Tab, пока игра идёт, — клавиша игры, а не переход к следующему полю."""
        return False if self.playing else super().focusNextPrevChild(forward)   # Tab — тоже клавиша игры

    def owns_keys(self):
        """Забирает ли окно клавиши себе (пока игра идёт)."""
        return self.playing

    def keyPressEvent(self, e):
        """Клавиша нажата: Escape отпускает пойманную мышь; остальное — игре (повторы при зажатой клавише не считаются)."""
        if e.key() == Qt.Key.Key_Escape:
            self.grab_mouse.stop()
            self.update()
        if not e.isAutoRepeat():
            self._press(key_name(e), True)
        # для полей ввода: здесь повторы при удержании нужны
        if e.key() in TYPED:
            self._send(typed=[TYPED[e.key()]])
        elif e.text().isprintable() and e.text():
            self._send(text=e.text())

    def keyReleaseEvent(self, e):
        """Клавиша отпущена — игре."""
        if not e.isAutoRepeat():
            self._press(key_name(e), False)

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

    def mousePressEvent(self, e):
        """Щёлкнули в окно игры: фокус сюда; если герой смотрит мышью — поймать мышь, как в собранной игре."""
        self.mouse = e.position()
        self.setFocus()
        # есть ли герой, который смотрит мышью: игра знает точно (могла сменить сцену); пока не сказала — по сцене в редакторе
        hero = self.hero if self.hero is not None else self.wants_mouse()
        if self.playing and not self.grab_mouse.active and hero and not self.over_ui and not self.cursor_free:
            self.grab_mouse.start()             # первый щелчок только берёт мышь
            return
        self._press(button_name(e), True)

    def mouseReleaseEvent(self, e):
        """Кнопка мыши отпущена — игре."""
        self._press(button_name(e), False)

    def mouseMoveEvent(self, e):
        """Мышь двигается: сдвиг — игре (у пойманной мыши — сдвиг, а не место)."""
        old, self.mouse = self.mouse, e.position()
        d = self.grab_mouse.moved(e.position()) if self.grab_mouse.active else e.position() - (old or e.position())
        self._send(dx=d.x(), dy=d.y())

    def leaveEvent(self, _e):
        """Мышь ушла из окна — игре: мыши над ней больше нет."""
        self.mouse = None
        self._send()

    def wheelEvent(self, e):
        """Колесо — игре."""
        self._send(wheel=e.angleDelta().y() / 120)

    def focusOutEvent(self, e):
        """Ушли из окна — отпустить мышь и все клавиши, чтобы ничего не залипло."""
        self.grab_mouse.stop()
        self.pressed.clear()            # ушли из окна — ничего не залипло
        self._send()
        super().focusOutEvent(e)

    # --- окно ---------------------------------------------------------------------------
    def showEvent(self, e):
        """Окно показали — сказать: когда игра стоит, включится вид из камеры (app/play.py, _update_preview)."""
        super().showEvent(e)
        self.visibility.emit()

    def hideEvent(self, e):
        """Окно спрятали — сказать: вид из камеры выключится, он нужен, только пока его видно."""
        super().hideEvent(e)
        self.visibility.emit()

    def resizeEvent(self, e):
        """Поменялся размер — попросить кадр нового размера."""
        super().resizeEvent(e)
        self.wake()

    def paintEvent(self, _event):
        """Нарисовать кадр игры (или подсказку, пока кадра нет) и FPS."""
        p = QPainter(self)
        if not self.image:
            p.fillRect(self.rect(), qt.theme_color("crust"))
            p.setPen(qt.text_color("subtext"))
            p.drawText(self.rect(), Qt.AlignmentFlag.AlignCenter, str(tr("play.starting" if self.session else "play.hint")))
            return
        area = self.area()
        if area != self.rect():
            p.fillRect(self.rect(), qt.theme_color("crust"))
        p.setRenderHint(QPainter.RenderHint.SmoothPixmapTransform)
        p.drawImage(area, self.image)
        if self.gizmos.isChecked() and (camera := self.camera_shown()):
            camera_guides.paint(p, area, camera)
        p.setPen(qt.theme_color("white"))
        corner = area.adjusted(14, 10, -14, -10)
        # разрешение, в котором рисует игра; присылают уменьшенную до окна копию (её 16.12: «надеюсь, рендерится в Full HD»)
        drawn = self.screen_size or (round(self.width() * self.devicePixelRatioF()), round(self.height() * self.devicePixelRatioF()))
        text = f"{drawn[0]}×{drawn[1]}   {self.fps} FPS" if self.playing else str(tr("play.preview"))
        p.drawText(corner, Qt.AlignmentFlag.AlignTop | Qt.AlignmentFlag.AlignRight, text)
        self.monitor.paint(p, area)
        if self.playing and self.wants_mouse():
            hint = tr("play.mouse_free" if self.grab_mouse.active else "play.mouse_take")
            p.drawText(corner, Qt.AlignmentFlag.AlignBottom | Qt.AlignmentFlag.AlignHCenter, str(hint))
