"""Лаунчер: окно перед редактором (её просьбы 10.12: «устала перезапускать, потом открывать проект, искать его папку»,
«лаунчер как Equestria Unity», «жаль, что не очень красиво»). Слева — логотип в цвете темы и разделы, справа — страница:
«Проекты» (launcher/pages.py, строки — launcher/rows.py) или «Новый проект» с шаблонами."""
from pathlib import Path

from PyQt6.QtCore import QSize, Qt, QUrl
from PyQt6.QtGui import QDesktopServices
from PyQt6.QtWidgets import QButtonGroup, QDialog, QHBoxLayout, QLabel, QPushButton, QStackedWidget, QVBoxLayout, QWidget

from ..kit import ROOT, call, tr
from .pages import NewProjectPage, ProjectsPage
from .projects import ProjectList

PAGES = ("projects", "new")


class Launcher(QDialog):
    def __init__(self, projects=None, theme=None):
        super().__init__()
        self.projects = projects or ProjectList()
        # папка проекта; fresh — шаблон нового проекта или False
        self.chosen = None
        self.fresh = False
        call(self.setWindowTitle, tr("launcher.title"))
        self.resize(1040, 640)
        self.list = ProjectsPage(self.projects)
        self.maker = NewProjectPage()
        self.pages = QStackedWidget()
        for page in (self.list, self.maker):
            self.pages.addWidget(page)
        row = QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        row.setSpacing(0)
        row.addWidget(self._side(theme))
        row.addWidget(self.pages, 1)
        self.list.open_wanted.connect(self.open_project)
        self.list.new_wanted.connect(lambda: self.show_page("new"))
        self.maker.create_wanted.connect(lambda folder, template: self.open_project(folder, fresh=template))
        self.show_page("projects")

    @property
    def table(self):
        return self.list.view

    @property
    def search(self):
        return self.list.search

    def _side(self, theme):
        side = QWidget()
        side.setObjectName("launcherSide")
        side.setFixedWidth(230)
        column = QVBoxLayout(side)
        column.setContentsMargins(14, 20, 14, 16)
        column.setSpacing(4)
        column.addLayout(self._logo(theme))
        column.addSpacing(18)
        self.nav, group = {}, QButtonGroup(self)
        for name in PAGES:
            button = QPushButton()
            button.setObjectName("nav")
            button.setCheckable(True)
            call(button.setText, tr(f"launcher.nav_{name}"))
            button.clicked.connect(lambda _=False, name=name: self.show_page(name))
            group.addButton(button)
            column.addWidget(button)
            self.nav[name] = button
        column.addStretch()
        docs = QPushButton()
        docs.setObjectName("nav")
        call(docs.setText, tr("launcher.docs"))
        docs.clicked.connect(lambda: QDesktopServices.openUrl(QUrl.fromLocalFile(str(ROOT.parents[1] / "docs" / "GUIDE.md"))))
        column.addWidget(docs)
        return side

    @staticmethod
    def _logo(theme):
        """Значок редактора в цвете темы (как заставка и значок окна) и название."""
        row = QHBoxLayout()
        picture = QLabel()
        name = QLabel("PG Engine")
        row.setSpacing(10)
        if theme is not None:
            from ..app.splash import app_icon
            picture.setPixmap(app_icon(theme).pixmap(QSize(40, 40)))
        name.setStyleSheet("font-size: 17px; font-weight: 700;")
        row.addWidget(picture)
        row.addWidget(name, 1)
        return row

    def show_page(self, name):
        self.pages.setCurrentIndex(PAGES.index(name))
        self.nav[name].setChecked(True)

    def fill(self):
        self.list.fill()

    def current(self):
        project = self.list.view.current()
        return str(project.path) if project is not None and project.exists else None

    def open_project(self, folder, fresh=False):
        if not folder or not Path(folder).is_dir() and not fresh:
            return
        if fresh:
            Path(folder).mkdir(parents=True, exist_ok=True)
        self.chosen = str(folder)
        self.fresh = fresh
        self.projects.touch(folder)
        self.accept()

    def keyPressEvent(self, event):
        """Enter — открыть выбранный проект, как двойной щелчок."""
        if event.key() in (Qt.Key.Key_Return, Qt.Key.Key_Enter) and self.pages.currentWidget() is self.list and self.current():
            return self.open_project(self.current())
        super().keyPressEvent(event)
