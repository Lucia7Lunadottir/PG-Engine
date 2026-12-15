"""Вкладка «Логика» (Blueprint): граф, справа переменные, сверху «Собрать» (её 10.12: «как пользоваться непонятно,
сохранять непонятно как»). «Собрать» = сохранить граф, собрать его в C# и собрать скрипты: после этого компонент
с именем логики можно добавить объекту."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QPushButton, QScrollArea, QVBoxLayout, QWidget

from ...kit import call, tr
from .interfaces import InterfacesPanel
from .types import TypesPanel
from .variables import VariablesPanel


class LogicPage(QWidget):
    build = pyqtSignal()
    new = pyqtSignal()
    collapse = pyqtSignal()
    section = "logic"           # главное окно спрашивает у вкладки, чей раздел выделять и показывать в «Свойствах»

    def __init__(self, doc, editor, project=lambda: None):
        """editor — связка графа «Логики» (app/graph_link.py): само поле — окно на C#, здесь его место.
        project — функция: папка открытого проекта (интерфейсы лежат в нём)."""
        super().__init__()
        self.editor = editor
        self.variables = VariablesPanel(doc, self.editor)
        self.interfaces = InterfacesPanel(doc, self.editor, project)
        self.types = TypesPanel(doc, project)
        self.editor.opened.connect(lambda _key: self.types.refresh())
        self.status = QLabel()
        how = QLabel()
        self.status.setObjectName("hint")
        self.editor.opened.connect(lambda key: self.tell("" if key else str(tr("logic.no_file"))))
        how.setObjectName("hint")
        how.setWordWrap(True)
        how.setContentsMargins(12, 4, 12, 0)
        call(how.setText, tr("logic.how"))
        body = QHBoxLayout()
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.addLayout(self._bar())
        column.addWidget(how)
        body.addWidget(self.editor.host, 1)
        body.addWidget(self._side())
        column.addLayout(body, 1)

    def _button(self, key, signal, tip=None):
        button = QPushButton()
        call(button.setText, tr(key))
        if tip:
            call(button.setToolTip, tr(tip))
        button.clicked.connect(signal)
        return button

    def _bar(self):
        """Сверху: новая логика, свернуть в метод, «Собрать» и что сейчас происходит."""
        bar = QHBoxLayout()
        bar.setContentsMargins(12, 8, 12, 0)
        self.button = self._button("logic.build", self.build, "logic.build_hint")
        self.button.setObjectName("accent")
        for widget in (self._button("logic.new_short", self.new), self._button("logic.collapse", self.collapse, "logic.collapse_tip"), self.button):
            bar.addWidget(widget)
        bar.addWidget(self.status, 1)
        return bar

    def _side(self):
        """Справа: переменные, под ними интерфейсы — с прокруткой."""
        side = QScrollArea()
        holder = QWidget()
        stack = QVBoxLayout(holder)
        stack.setContentsMargins(0, 0, 0, 0)
        stack.addWidget(self.variables)
        stack.addWidget(self.interfaces)
        stack.addWidget(self.types)
        stack.addStretch(1)
        side.setWidget(holder)
        side.setWidgetResizable(True)
        side.setFixedWidth(272)
        return side

    def tell(self, text):
        self.status.setText(text)
