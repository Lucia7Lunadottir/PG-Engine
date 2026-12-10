"""Команды пульта для идущей игры: подержать клавиши и посмотреть, что игра получила.
Её 10.12: «мы тестируем, для этого и создан пульт» — проверять игру в открытом редакторе, а не в копиях."""
from PyQt6.QtCore import QTimer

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
