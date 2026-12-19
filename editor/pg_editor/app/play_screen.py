"""Режим экрана и разрешение, которые игрок выбрал в меню игры, — в окне Game редактора.

В собранной игре их применяет само окно игры (engine/src/PG.EditorHost/Player/PlayerRun.cs). В редакторе, как Play
Maximized в Unity: разрешение — размер картинки окна Game, «Полный экран» — окно Game на весь редактор, «Окно» — обратно.
"""


class PlayScreen:
    def __init__(self, window, view):
        self.window = window
        self.view = view
        self.maximized = False          # окно Game развернула игра — она и вернёт, и остановка Play вернёт

    def use(self, message):
        width, height = message.get("width", 0), message.get("height", 0)
        if width > 0 and height > 0:
            self.view.use_size(width, height)
        full = message.get("fullscreen")
        maximizer = self.window.maximizer
        if full is True and maximizer.saved is None:
            self.window.tabs.setCurrentWidget(self.view)
            maximizer.toggle(self.window.tabs.dock_of(self.view))      # док «Игры» — на весь редактор
            self.maximized = True
        elif full is False and self.maximized:
            self.reset()

    def reset(self):
        """Play остановили или выбрали «Окно»: раскладка — как до разворота."""
        if self.maximized:
            self.window.maximizer.restore()
        self.maximized = False
