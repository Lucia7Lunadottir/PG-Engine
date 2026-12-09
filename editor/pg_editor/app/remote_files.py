"""Команды пульта для файлов проекта в новых «Свойствах»: скрипт и звук (PG.Editor/Inspector/SectionPage.cs, SoundPage.cs).
Звук играет тот же плеер редактора, что и у старых «Свойств»: послушать можно только одно сразу."""
from pathlib import Path

from .remote_base import RemoteError, command


class FileCommands:
    def _file(self, path):
        if not Path(path).is_file():
            raise RemoteError(f"no file {path}")
        return str(path)

    @command
    def open_script(self, path):
        """Open a script file of the project in the code editor."""
        self.window.inspector.script_wanted.emit(self._file(path))

    @command
    def sound_look(self, path):
        """Ask for a sound's length and picture; the answer comes later as a "sound_look" message."""
        self.window.sound.link.look(self._file(path))

    @command
    def sound_play(self, path, start=0.0, loop=None):
        """Listen from start seconds; loop — [start, end] seconds to repeat, or none. Where it plays comes as "sound_at" messages."""
        self.window.sound.play(self._file(path), float(start), tuple(loop) if loop else None)

    @command
    def sound_stop(self):
        """Stop listening."""
        self.window.sound.link.silence()

    @command
    def sound_loop(self, path, start, end):
        """Keep loop marks in the file's passport: start and end seconds; zeros — no loop."""
        self.window.sound.set_loop(self._file(path), float(start), float(end))
