"""Открывает «Настройки» и относит их в файл и в движок."""
from PyQt6.QtCore import QObject, Qt

from ..core import project_settings
from ..panels.input.panel import InputEditor
from ..panels.settings import SettingsWindow
from ..scene.game_keys import GameKeys
from .layers_window import LayersWindow


def use_input_settings(values):
    """Что из «Управление: настройки» нужно самому редактору: куда идут клавиши в Play."""
    GameKeys.always = values.get("Input", {}).get("PlayModeInputBehavior") == "AllDeviceInputAlwaysGoesToGameView"


class SettingsActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.shown = None

    def open(self, page=""):
        """page — какую страницу сразу показать."""
        workspace = self.window.workspace
        if not workspace.project:
            return workspace.explain("assets.no_project")
        if self.shown is None:
            self.shown = SettingsWindow(self.window.doc, workspace.project, self.window)
            self.shown.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
            self.shown.assets = self.window.assets          # чужую картинку копирует в проект
            self.shown.point_at = self.window.references.point_at
            self.shown.changed.connect(self._changed)
            self.shown.link.connect(self._go)
            self.shown.makers = {"input": self._input, "layers": self._layers}
            self.shown.destroyed.connect(lambda: setattr(self, "shown", None))
        self.shown.show()
        self.shown.raise_()
        if page:
            self.shown.choose(page)
        return self.shown

    # --- окна прямо на страницах «Настроек» (её просьба 10.12: показывать, а не кнопку «Открыть») ---------------
    def _input(self):
        """Та же «Управление», что во вкладке: обе правят один документ. Геймпад слышен и здесь — для «Слушать»."""
        editor = InputEditor(self.window.doc)
        watch = self.window.controls.watch
        watch.changed.connect(editor.show_gamepads)
        editor.shown.connect(lambda on: watch.start() if on else watch.stop())
        return editor

    def _layers(self):
        layers = LayersWindow(self.window.workspace.project)
        layers.setWindowFlags(Qt.WindowType.Widget)          # не отдельное окно, а часть страницы
        layers.changed.connect(self.window.inspector.refresh)
        return layers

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
        pages = {"ui": window.ui_page, "input": window.input_editor, "shader": window.shader_page, "animator": window.animator}
        if name in pages:
            window.tabs.setCurrentWidget(pages[name])
        elif name == "build":
            window.builds.open()
        elif name == "layers":
            window.show_layers()
        elif dock := window.docks.get(name):
            dock.show()
            dock.raise_()
