"""Готовые куски страницы «Свойств»: строка-подсказка сверху, кнопка «Добавить компонент» внизу, то, что под настройками файла."""
from pathlib import Path

from PyQt6.QtWidgets import QLabel, QPushButton

from ...core import schema
from ...kit import call, tr
from .model_contents import model_page
from .rig_card import RigSummary
from .texture_preview import TexturePreview


def page_note(ids, section):
    """Строка сверху: «ничего не выделено», «выделено 3» или имя файла (у материала, модели, данных).
    Объекту сцены строка не нужна — у него шапка с именем; тогда None."""
    note = QLabel()
    note.setWordWrap(True)
    note.setContentsMargins(14, 12, 14, 8)
    note.setObjectName("hint")                  # стиль подсказки из темы редактора
    if not ids:
        call(note.setText, tr("inspector.empty"))
    elif len(ids) > 1:
        note.setObjectName("cardTitle")
        call(note.setText, tr("inspector.many", len(ids)))
    elif section in ("materials", "models", "textures", "data"):
        note.setText(ids[-1])
    else:
        return None
    return note


def scripts_note(items):
    """Скрипты не собрались, а у объекта есть компонент из них — плашка: поля могут быть старыми, ошибка — в «Консоли»."""
    mine = any(schema.is_project_component(name) for item in items for name in item.get("components", {}))
    if not (schema.SCRIPTS["broken"] and mine):
        return None
    note = QLabel()
    note.setWordWrap(True)
    note.setContentsMargins(14, 10, 14, 10)
    note.setObjectName("warning")
    call(note.setText, tr("inspector.scripts_stale"))
    return note


def add_component_button(open_menu):
    """Кнопка «Добавить компонент». open_menu(кнопка) — показать список компонентов под ней."""
    add = QPushButton()
    add.setObjectName("addComponent")
    call(add.setText, tr("inspector.add_component"))
    add.clicked.connect(lambda: open_menu(add))
    return add


def file_extras(section, doc, project, key, open_file):
    """Что показать под настройками файла: у модели — материалы, что внутри и скелет; у картинки — превью."""
    if section == "textures":
        return (TexturePreview(doc, Path(project) / key, key),)
    return (*model_page(doc, project, key, open_file), RigSummary(key))
