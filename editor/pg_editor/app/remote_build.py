"""Команды пульта для окна «Сборка игры» (оно на C#: engine/src/PG.Editor/Build/BuildWindow.cs)."""
from PyQt6.QtWidgets import QFileDialog

from ..kit import tr
from .remote_base import RemoteError, command


class BuildCommands:
    @property
    def _build(self):
        shown = self.window.builds.shown
        if shown is None:
            raise RemoteError("the Build window is not open: build_open first")
        return shown

    @command
    def build_open(self):
        """Open the Build window (needs an open project)."""
        if self.window.builds.open() is None:
            raise RemoteError("no project is open")

    @command
    def build_state(self):
        """What the Build window shows: the form (profiles, target, folder, defines, size, options, graphics APIs, scenes) and the build progress."""
        return self._build.state()

    @command
    def build_edit(self, values):
        """Change fields of the chosen build profile: target, folder, defines, width, height, scenes, graphics, auto_graphics, fullscreen, background, vsync, protect, strip."""
        self._build.edit(dict(values))

    @command
    def build_profile(self, do, index=-1, title=""):
        """Build profiles: do = choose (index), add (a copy of the chosen one), remove (the chosen one), rename (index, title)."""
        link = self._build
        if do == "choose":
            link.choose(int(index))
        elif do == "add":
            link.add()
        elif do == "remove":
            link.remove()
        elif do == "rename":
            link.rename(int(index), str(title))
        else:
            raise RemoteError("do is choose, add, remove or rename")

    @command
    def build_start(self, run=False):
        """Build the game with the chosen profile; run — start it afterwards (Linux)."""
        self._build.build_wanted.emit(bool(run))

    @command
    def build_stop(self):
        """Stop the running build."""
        self._build.stop_wanted.emit()

    @command
    def build_show(self, what):
        """Open what the Build window links to: folder — the built game's folder, game — name, icon and version in Settings."""
        if what == "folder":
            self._build.folder_wanted.emit()
        elif what == "game":
            self._build.settings_wanted.emit()
        else:
            raise RemoteError("what is folder or game")

    @command
    def build_browse(self):
        """Ask the user for the build folder with the system dialog and set it."""
        link = self._build
        if folder := QFileDialog.getExistingDirectory(self.window, str(tr("build.folder")), link.values["folder"]):
            link.edit({"folder": folder})
        return link.values["folder"]
