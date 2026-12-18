"""Команды пульта для окна «Настройки» (оно на C#: engine/src/PG.Editor/Settings/SettingsWindow.cs)."""
from ..core import settings_pages
from .remote_base import RemoteError, command, edit


class SettingsCommands:
    @property
    def _settings(self):
        return self.window.settings_window.link

    @command
    def settings_state(self):
        """What the Settings window shows: groups of pages (with words to search by) and the open page with its fields and values."""
        return self._settings.state()

    @command
    def settings_choose(self, name):
        """Open a page of the Settings by its name (Game, Quality, PostProcessing, input…)."""
        if settings_pages.find(name) is None:
            raise RemoteError(f"no settings page {name}")
        self._settings.choose(name)

    @command
    def settings_set(self, name, value):
        """Change a project setting on the open page. It is written to the project file at once and is not undone by Ctrl+Z."""
        if not self._settings.set(str(name), value):
            raise RemoteError(f"no project setting {name} on the page {self._settings.page}")

    @edit
    def settings_add(self):
        """The open page is about a scene component that is not in the scene yet: create an object with it."""
        return self._settings.add()

    @command
    def settings_go(self, name):
        """A link page: open the other window (build, ui, shader, animator, profiler, mixer)."""
        self._settings.go(str(name))
