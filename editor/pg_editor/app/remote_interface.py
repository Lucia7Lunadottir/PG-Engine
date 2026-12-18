"""Команды пульта для полосы «что открыто / ＋ / экран» над окнами вкладки «Интерфейс» (InterfaceBar.cs на C#)."""
from .interface_link import NEW, SCREENS
from .remote_base import RemoteError, command, edit


class InterfaceCommands:
    @property
    def _interface(self):
        """Вкладка «Интерфейс» (app/interface_link.py)."""
        return self.window.ui_page

    @command
    def interface_state(self):
        """What the bar over the Interface tab shows: canvases and pages to open, the open one, screens to check, what the plus creates."""
        return self._interface.state()

    @command
    def interface_open(self, key):
        """Open a canvas (canvas:<id>) or an HTML page (page:<file>) of the project on the Interface tab."""
        if key not in [key for key, _title in self._interface.items()]:
            raise RemoteError(f"nothing to open by {key!r}")
        self._interface.choose(str(key))

    @edit
    def interface_new(self, kind):
        """Plus button: a new canvas in the scene (kind = canvas) or a new HTML page in the project (kind = page); the tab shows it."""
        if kind not in NEW:
            raise RemoteError(f"no kind {kind}: {', '.join(NEW)}")
        self._interface.create(kind)

    @command
    def interface_screen(self, number):
        """Which screen to check the interface on: its number in the list of screens."""
        number = int(number)
        if not 0 <= number < len(SCREENS):
            raise RemoteError(f"no screen {number}")
        self._interface.choose_screen(number)
