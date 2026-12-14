"""Команды пульта для окна «Консоль» (оно на C#: engine/src/PG.Editor/Console/ConsoleWindow.cs). Сообщения хранит app/console.py."""
from .remote_base import command


class ConsoleCommands:
    @command
    def console_lines(self, kinds=None, search=""):
        """What the Console window shows: the latest messages of these kinds (info, warning, error) containing the search text, counters by kind, icons."""
        wanted = set(kinds) if kinds is not None else {"info", "warning", "error"}
        return self.window.console.shown(wanted, str(search or ""))

    @command
    def console_text(self, n):
        """The full text of message number n."""
        return self.window.console.text_of(int(n))

    @command
    def console_clear(self):
        """Clear the Console."""
        self.window.console.clear()

    @command
    def console_collapse(self, on):
        """Collapse equal messages in a row into one line with a counter (from now on)."""
        self.window.console.collapse = bool(on)

    @command
    def console_open(self, n):
        """Open the code at the place named in message n (File.cs:line), like double clicking it."""
        self.window.console.open(int(n))
