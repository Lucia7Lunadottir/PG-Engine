"""Лаунчер: окно со списком проектов перед редактором (её просьба 10.12: «устала перезапускать, потом открывать проект,
искать его папку»). Двойной щелчок — открыть; «Новый проект» — создать; «Добавить» — проект с диска."""
from datetime import datetime
from pathlib import Path

from PyQt6.QtCore import QUrl, Qt
from PyQt6.QtGui import QDesktopServices
from PyQt6.QtWidgets import (QDialog, QFileDialog, QHBoxLayout, QHeaderView, QInputDialog, QLabel, QLineEdit, QMenu, QPushButton,
                             QTreeWidget, QTreeWidgetItem, QVBoxLayout)

from ..kit import call, tr
from .projects import ProjectList

PATH = Qt.ItemDataRole.UserRole


class Launcher(QDialog):
    def __init__(self, projects=None):
        super().__init__()
        self.projects = projects or ProjectList()
        self.chosen, self.fresh = None, False          # папка проекта; fresh — создать его
        call(self.setWindowTitle, tr("launcher.title"))
        self.resize(900, 560)
        self.search, self.table = QLineEdit(), QTreeWidget()
        self._layout()
        self.fill()

    def _layout(self):
        page = QVBoxLayout(self)
        page.setContentsMargins(24, 20, 24, 20)
        page.setSpacing(14)
        head = QHBoxLayout()
        title = QLabel()
        call(title.setText, tr("launcher.projects"))
        title.setStyleSheet("font-size: 20px; font-weight: 600;")
        head.addWidget(title)
        head.addStretch()
        for key, slot in (("launcher.add", self.add), ("launcher.new", self.new)):
            button = QPushButton()
            call(button.setText, tr(key))
            button.clicked.connect(slot)
            head.addWidget(button)
        page.addLayout(head)
        call(self.search.setPlaceholderText, tr("launcher.search"))
        self.search.textChanged.connect(lambda _text: self.fill())
        page.addWidget(self.search)
        self._table()
        page.addWidget(self.table, 1)
        bottom = QHBoxLayout()
        bottom.addStretch()
        self.open_button = QPushButton()
        call(self.open_button.setText, tr("launcher.open"))
        self.open_button.setDefault(True)
        self.open_button.clicked.connect(lambda: self.open_project(self.current()))
        bottom.addWidget(self.open_button)
        page.addLayout(bottom)

    def _table(self):
        table = self.table
        table.setRootIsDecorated(False)
        table.setColumnCount(3)
        table.setHeaderLabels([str(tr(k)) for k in ("launcher.name", "launcher.folder", "launcher.opened")])
        table.header().setSectionResizeMode(1, QHeaderView.ResizeMode.Stretch)
        table.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        table.customContextMenuRequested.connect(self._menu)
        table.itemDoubleClicked.connect(lambda item, _column: self.open_project(item.data(0, PATH)))
        table.currentItemChanged.connect(lambda *_: self.open_button.setEnabled(self.current() is not None))

    def fill(self):
        self.table.clear()
        words = self.search.text().strip().lower()
        for project in self.projects.sorted():
            if words and words not in str(project.path).lower():
                continue
            when = datetime.fromtimestamp(project.opened).strftime("%d.%m.%Y %H:%M") if project.opened else ""
            item = QTreeWidgetItem([project.name, str(project.path), when if project.exists else str(tr("launcher.missing"))])
            item.setData(0, PATH, str(project.path))
            item.setDisabled(not project.exists)
            self.table.addTopLevelItem(item)
        for column in (0, 2):
            self.table.resizeColumnToContents(column)
        first = self.table.topLevelItem(0)
        if first is not None:
            self.table.setCurrentItem(first)
        self.open_button.setEnabled(self.current() is not None)

    def current(self):
        item = self.table.currentItem()
        return item.data(0, PATH) if item is not None and not item.isDisabled() else None

    def open_project(self, folder, fresh=False):
        if not folder or not Path(folder).is_dir() and not fresh:
            return
        self.chosen, self.fresh = str(folder), fresh
        self.projects.touch(folder)
        self.accept()

    def add(self):
        folder = QFileDialog.getExistingDirectory(self, str(tr("launcher.add")))
        if folder:
            self.open_project(folder)

    def new(self):
        parent = QFileDialog.getExistingDirectory(self, str(tr("launcher.new_where")))
        if not parent:
            return
        name, ok = QInputDialog.getText(self, str(tr("launcher.new")), str(tr("launcher.new_name")), text="My Game")
        if ok and name.strip():
            folder = Path(parent) / name.strip()
            folder.mkdir(parents=True, exist_ok=True)
            self.open_project(folder, fresh=True)

    def _menu(self, at):
        item = self.table.itemAt(at)
        if item is None:
            return
        path, menu = item.data(0, PATH), QMenu(self)
        for key, action in (("launcher.open", lambda: self.open_project(path)),
                            ("launcher.show", lambda: QDesktopServices.openUrl(QUrl.fromLocalFile(path))),
                            ("launcher.forget", lambda: (self.projects.remove(path), self.fill()))):
            menu.addAction(str(tr(key))).triggered.connect(lambda _=False, a=action: a())
        menu.exec(self.table.viewport().mapToGlobal(at))
