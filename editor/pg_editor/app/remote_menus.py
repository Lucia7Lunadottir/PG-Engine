"""Всплывающее меню для окон на C# (engine/src/PG.Editor/PopupMenu.cs): настоящее меню Qt поверх всего, у курсора.
Меню, нарисованное внутри окна, не помещалось в низкой панели («Проект» внизу): пункты уходили за её край."""
from PyQt6.QtGui import QCursor
from PyQt6.QtWidgets import QApplication, QMenu

from .remote_base import command


def fill(menu, items, path, found):
    """Сложить пункты в меню Qt; found — действие Qt -> путь до пункта (номера во вложенных меню)."""
    for index, item in enumerate(items):
        if not item["title"]:
            menu.addSeparator()
        elif item["items"]:
            fill(menu.addMenu(item["title"]), item["items"], [*path, index], found)
        else:
            action = menu.addAction(item["title"])
            action.setEnabled(bool(item["on"]))
            found[action] = [*path, index]


class MenuCommands:
    @command
    def popup_menu(self, items):
        """Show a popup menu at the cursor: items {title, on, items}; an empty title is a separator. Returns the path of
        the chosen item (indexes through submenus), [] if nothing was chosen, or none if there is no screen to show it on."""
        if QApplication.platformName() == "offscreen":
            return None                     # экрана нет (тесты): окно нарисует меню само
        menu, found = QMenu(self.window), {}
        fill(menu, items, [], found)
        patience = self.window.extensions.patience
        patience.stop()                     # пока меню открыто, окна ждут ответа: это не «зависли»
        chosen = menu.exec(QCursor.pos())
        patience.start()
        return found.get(chosen, [])
