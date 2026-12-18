"""Меню «Создать», разложенное по группам. Одно и то же в главном окне и в дереве объектов."""
from PyQt6.QtWidgets import QMenu

from ..core import presets
from ..kit import call, tr


def fill_create_menu(menu, create):
    """create(имя заготовки). Возвращает подменю: их надо хранить, чтобы они переводились."""
    result = []
    for group, names in presets.menu_groups().items():
        sub = QMenu(menu)
        call(sub.setTitle, tr(f"group.{group}"))
        menu.addMenu(sub)
        result.append(sub)
        for name in names:
            action = sub.addAction("")
            call(action.setText, tr(f"preset.{name}"))
            action.triggered.connect(lambda _=False, name=name: create(name))
            result.append(action)
    return result
