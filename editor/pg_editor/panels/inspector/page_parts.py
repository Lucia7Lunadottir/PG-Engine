"""Готовые куски страницы «Свойств»: строка-подсказка сверху и кнопка «Добавить компонент» внизу."""
from PyQt6.QtWidgets import QLabel, QPushButton

from ...kit import call, tr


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


def add_component_button(open_menu):
    """Кнопка «Добавить компонент». open_menu(кнопка) — показать список компонентов под ней."""
    add = QPushButton()
    add.setObjectName("addComponent")
    call(add.setText, tr("inspector.add_component"))
    add.clicked.connect(lambda: open_menu(add))
    return add
