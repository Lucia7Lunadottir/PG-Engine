"""Команды пульта для идущей игры: подержать клавиши и посмотреть, что игра получила.
Её 10.12: «мы тестируем, для этого и создан пульт» — проверять игру в открытом редакторе, а не в копиях."""
import math

from PyQt6.QtCore import QPointF, Qt, QTimer
from PyQt6.QtGui import QMouseEvent

from .remote_base import RemoteError, command


class PlayCommands:
    @command
    def press(self, keys, seconds=1.0):
        """Hold keys in the running game for seconds, as if pressed in the Game window: names like 'Key/W', 'Key/Space', 'Mouse/Left'."""
        view = self._playing_view()
        names = [keys] if isinstance(keys, str) else list(keys)
        view.pressed.update(names)
        view._send()
        QTimer.singleShot(int(float(seconds) * 1000), lambda: (view.pressed.difference_update(names), view._send()))
        return names

    @command
    def move_mouse(self, seconds=2.0, per_second=500, radius=200):
        """Move the mouse over the Game window in circles for seconds, per_second moves a second — as a hand turning the camera."""
        view = self._playing_view()
        total = int(float(seconds) * int(per_second))
        tick_ms = 4
        per_tick = max(1, round(int(per_second) * tick_ms / 1000))
        state = {"sent": 0}
        timer = QTimer(view)

        def step():
            for _ in range(per_tick):
                if state["sent"] >= total:
                    timer.stop()
                    timer.deleteLater()
                    return
                angle = state["sent"] * 0.05
                middle = QPointF(view.rect().center())
                place = middle + QPointF(math.cos(angle), math.sin(angle)) * float(radius)
                view.mouseMoveEvent(QMouseEvent(QMouseEvent.Type.MouseMove, place, Qt.MouseButton.NoButton,
                                                Qt.MouseButton.NoButton, Qt.KeyboardModifier.NoModifier))
                state["sent"] += 1

        timer.timeout.connect(step)
        timer.start(tick_ms)
        return total

    @command
    def look(self, dx=0.0, dy=0.0):
        """Move the mouse once by dx, dy points over the running game, as a hand turning the camera (dy < 0 — up)."""
        view = self._playing_view()
        view._send(dx=float(dx), dy=float(dy))
        return [float(dx), float(dy)]

    @command
    def input_state(self):
        """What the running game receives: device, pressed controls and every action's [x, y, held]. The first call starts watching; ask again."""
        view = self._playing_view()
        session = view.session
        if getattr(session, "heard_controls", None) is None:
            session.heard_controls = {}
            session.controls.connect(lambda state: setattr(session, "heard_controls", state))
            session.send(type="watch_input", on=True)
        return session.heard_controls

    def _playing_view(self):
        view = self.window.game_view
        if not view.playing or view.session is None:
            raise RemoteError("the game is not running: call 'play' first")
        return view
