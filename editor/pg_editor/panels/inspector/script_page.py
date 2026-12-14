"""Скрипт в «Свойствах»: щёлкнули по .cs в «Проекте» — видно код и кнопку «открыть»."""
from pathlib import Path

from PyQt6.QtWidgets import QLabel, QPushButton, QVBoxLayout, QWidget

from ...kit import call, tr
from ...widgets.code_view import CodeView


def script_page(path, wanted):
    """wanted(путь) — открыть скрипт в редакторе кода."""
    page = QWidget()
    button = QPushButton()
    page.setObjectName("inspectorPage")
    column = QVBoxLayout(page)
    title = QLabel(Path(path).name)
    title.setObjectName("cardTitle")
    call(button.setText, tr("inspector.code"))
    button.clicked.connect(lambda: wanted(str(path)))
    for widget in (title, button, CodeView(Path(path).read_text(encoding="utf-8", errors="replace"))):
        column.addWidget(widget)
    return page
