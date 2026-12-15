"""Открывает «Настройки» (само окно — на C#: engine/src/PG.Editor/Settings) и относит их в файл и в движок."""
from PyQt6.QtCore import QObject

from ..core import project_settings
from ..scene.game_keys import GameKeys
from .settings_link import SettingsLink


def use_input_settings(values):
    """Что из «Управление: настройки» нужно самому редактору: куда идут клавиши в Play."""
    GameKeys.always = values.get("Input", {}).get("PlayModeInputBehavior") == "AllDeviceInputAlwaysGoesToGameView"


class SettingsActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.link = SettingsLink(window.doc, window.workspace)     # какая страница открыта и что на ней
        self.link.saved.connect(self._changed)
        self.link.link.connect(self._go)

    def open(self, page=""):
        """page — какую страницу сразу показать. Возвращает связку окна; без проекта — подсказку."""
        workspace = self.window.workspace
        if not workspace.project:
            return workspace.explain("assets.no_project")
        if page:
            self.link.choose(page)
        self.window.extensions.windows.open_dialog("settings")
        return self.link

    def _changed(self, values):
        try:
            project_settings.save(self.window.workspace.project, values)
        except OSError as error:
            return self.window.workspace.error("file.save_failed", error)
        self.window.builds.game_changed()
        use_input_settings(values)
        for engine in (self.window.engine, self.window.play.session):
            if engine:
                engine.send(type="settings", settings=values)
        self.window.viewport.refresh()

    def _go(self, name):
        window = self.window
        pages = {"ui": window.ui_page, "input": window.input.host, "shader": window.shader_page.host, "animator": window.animator.host}
        if name in pages:
            window.tabs.setCurrentWidget(pages[name])
        elif name == "build":
            window.builds.open()
        elif name == "layers":
            window.show_layers()
        elif dock := window.docks.get(name):
            dock.show()
            dock.raise_()
