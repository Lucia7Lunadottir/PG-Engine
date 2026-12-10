"""Вкладка «Логика» (Blueprint): граф, справа переменные, сверху «Собрать» (её 10.12: «как пользоваться непонятно,
сохранять непонятно как»). «Собрать» = сохранить граф, собрать его в C# и собрать скрипты: после этого компонент
с именем логики можно добавить объекту."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QPushButton, QScrollArea, QVBoxLayout, QWidget

from ...kit import call, tr
from ..graph.panel import GraphEditor
from .interfaces import InterfacesPanel
from .variables import VariablesPanel


class LogicPage(QWidget):
    build = pyqtSignal()
    new = pyqtSignal()
    section = "logic"           # главное окно спрашивает у вкладки, чей раздел выделять и показывать в «Свойствах»

    def __init__(self, doc, project=lambda: None):
        """project — функция: папка открытого проекта (интерфейсы лежат в нём)."""
        super().__init__()
        self.editor = GraphEditor(doc, "logic")
        self.variables = VariablesPanel(doc, self.editor)
        self.interfaces = InterfacesPanel(doc, self.editor, project)
        bar, body, column = QHBoxLayout(), QHBoxLayout(), QVBoxLayout(self)
        bar.setContentsMargins(12, 8, 12, 0)
        self.button, self.status, how = QPushButton(), QLabel(), QLabel()
        self.button.setObjectName("accent")
        call(self.button.setText, tr("logic.build"))
        call(self.button.setToolTip, tr("logic.build_hint"))
        self.button.clicked.connect(self.build)
        fresh = QPushButton()
        call(fresh.setText, tr("logic.new_short"))
        fresh.clicked.connect(self.new)
        self.editor.opened.connect(lambda key: self.tell("" if key else str(tr("logic.no_file"))))
        how.setObjectName("hint")
        how.setWordWrap(True)
        call(how.setText, tr("logic.how"))
        self.status.setObjectName("hint")
        bar.addWidget(fresh)
        bar.addWidget(self.button)
        bar.addWidget(self.status, 1)
        column.setContentsMargins(0, 0, 0, 0)
        column.addLayout(bar)
        column.addWidget(how)
        body.addWidget(self.editor, 1)
        side, holder = QScrollArea(), QWidget()           # справа: переменные, под ними интерфейсы
        stack = QVBoxLayout(holder)
        stack.setContentsMargins(0, 0, 0, 0)
        stack.addWidget(self.variables)
        stack.addWidget(self.interfaces)
        stack.addStretch(1)
        side.setWidget(holder)
        side.setWidgetResizable(True)
        side.setFixedWidth(272)
        body.addWidget(side)
        column.addLayout(body, 1)
        how.setContentsMargins(12, 4, 12, 0)

    def tell(self, text):
        self.status.setText(text)
