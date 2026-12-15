"""Всплывающее меню для окон на C# (engine/src/PG.Editor/PopupMenu.cs): настоящее меню Qt поверх всего, у курсора.
Меню, нарисованное внутри окна, не помещалось в низкой панели («Проект» внизу): пункты уходили за её край."""
from PyQt6.QtGui import QCursor
from PyQt6.QtWidgets import QApplication, QMenu

from ..core import field_text, schema
from ..kit import tr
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

    @command
    def field_menu(self, field, value):
        """The context menu of an Inspector field: Copy, Paste, Reset. field — {name, kind, default, min, max, options}, value — what
        the field holds now. Copy goes to the clipboard here; for Paste and Reset returns {value} to write; otherwise {}."""
        if QApplication.platformName() == "offscreen":
            return {}                       # экрана нет (тесты): показывать негде
        about = schema.Field(field["name"], field["kind"], field["default"], min=field["min"], max=field["max"], options=tuple(field["options"]))
        clipboard = QApplication.clipboard()
        pasted = field_text.from_text(clipboard.text(), about)
        menu = QMenu(self.window)
        copy = menu.addAction(str(tr("field.copy")))
        paste = menu.addAction(str(tr("field.paste")))
        paste.setEnabled(pasted is not None)
        menu.addSeparator()
        reset = menu.addAction(str(tr("field.reset")))
        reset.setEnabled(value != about.default)
        patience = self.window.extensions.patience
        patience.stop()
        chosen = menu.exec(QCursor.pos())
        patience.start()
        if chosen is copy:
            clipboard.setText(field_text.to_text(value))
        return {"value": pasted} if chosen is paste else {"value": about.default} if chosen is reset else {}
