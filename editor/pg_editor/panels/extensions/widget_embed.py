"""Виджет «окно внутри окна»: страница «Настроек», на которой стоит другое окно целиком («Управление», «Слои и теги»).
Окно на C# говорит только имя (элемент с классом pg-embed, имя — в title); само место со вторым видом окна даёт хозяин
(WidgetView.embed, его ставит ExtensionWindows)."""
from PyQt6.QtWidgets import QVBoxLayout, QWidget

from .widget_kinds import Kind, Made

TALL = 460              # окну внутри нужна своя высота: страница прокручивается, и без неё оно сжалось бы в полоску


class Embed(Kind):
    def make(self, name, tell, view):
        box = QWidget()
        box.setMinimumHeight(TALL)
        column = QVBoxLayout(box)
        column.setContentsMargins(0, 0, 0, 0)
        made = Made(name, box)
        made.view = view
        made.inside = ""                # какое окно стоит сейчас
        return made

    def show(self, made, node, attributes):
        wanted = attributes.get("title", "")
        embed = getattr(made.view, "embed", None)
        if wanted == made.inside or embed is None:
            return
        made.inside = wanted
        column = made.widget.layout()
        while column.count():           # страницу сменили на другую с окном: прежнее место закрыть
            old = column.takeAt(0).widget()
            old.hide()
            old.deleteLater()
        if wanted:
            column.addWidget(embed(wanted))
