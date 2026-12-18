"""Страницы лаунчера: «Проекты» (список, поиск, добавить с диска) и «Новый проект» (шаблон, название, где), как в
Equestria Unity и Unity Hub. Сами ничего не открывают: говорят окну (launcher/window.py), что выбрали."""
from pathlib import Path

from PyQt6.QtCore import QUrl, Qt, pyqtSignal
from PyQt6.QtGui import QDesktopServices
from PyQt6.QtWidgets import (QFileDialog, QFormLayout, QGridLayout, QHBoxLayout, QLabel, QLineEdit, QMenu, QPushButton,
                             QScrollArea, QStackedWidget, QToolButton, QVBoxLayout, QWidget)

from ..kit import call, tr
from .rows import ProjectView

from ..core.project_templates import LAUNCHER as TEMPLATES      # шаблон, значок; что в нём — core/project_templates.py


def _button(key, name=""):
    button = QPushButton()
    call(button.setText, tr(key))
    if name:
        button.setObjectName(name)
    return button


def _title(key):
    label = QLabel()
    label.setObjectName("launcherTitle")
    call(label.setText, tr(key))
    return label


class ProjectsPage(QWidget):
    open_wanted = pyqtSignal(str)
    new_wanted = pyqtSignal()

    def __init__(self, projects):
        super().__init__()
        self.projects = projects
        self.search = QLineEdit()
        self.view = ProjectView()
        self.empty = QLabel()
        page = QVBoxLayout(self)
        head = QHBoxLayout()
        page.setContentsMargins(28, 24, 28, 24)
        page.setSpacing(16)
        head.addWidget(_title("launcher.projects"))
        head.addStretch()
        add = _button("launcher.add")
        new = _button("launcher.new", "primary")
        add.clicked.connect(self.add)
        new.clicked.connect(self.new_wanted.emit)
        head.addWidget(add)
        head.addWidget(new)
        page.addLayout(head)
        call(self.search.setPlaceholderText, tr("launcher.search"))
        self.search.setClearButtonEnabled(True)
        self.search.textChanged.connect(lambda _text: self.fill())
        page.addWidget(self.search)
        self.stack = QStackedWidget()
        self.empty.setObjectName("hint")
        self.empty.setWordWrap(True)
        call(self.empty.setText, tr("launcher.empty"))
        self.stack.addWidget(self.view)
        self.stack.addWidget(self.empty)
        page.addWidget(self.stack, 1)
        self.view.opened.connect(lambda project: project.exists and self.open_wanted.emit(str(project.path)))
        self.view.starred.connect(lambda project: (self.projects.star(project.path), self.fill()))
        self.view.menu_wanted.connect(self._menu)
        self.fill()

    def fill(self):
        words = self.search.text().strip().lower()
        shown = [project for project in self.projects.sorted() if not words or words in str(project.path).lower()]
        self.view.rows.show(shown)
        self.stack.setCurrentWidget(self.view if shown or words else self.empty)
        if shown:
            self.view.setCurrentIndex(self.view.rows.index(0))

    def add(self):
        folder = QFileDialog.getExistingDirectory(self, str(tr("launcher.add")))
        if folder:
            self.open_wanted.emit(folder)

    def _menu(self, project, at):
        menu = QMenu(self)
        path = str(project.path)
        for key, action, able in (("launcher.open", lambda: self.open_wanted.emit(path), project.exists),
                                  ("launcher.star" if not project.starred else "launcher.unstar", lambda: (self.projects.star(path), self.fill()), True),
                                  ("launcher.show", lambda: QDesktopServices.openUrl(QUrl.fromLocalFile(path)), project.exists),
                                  ("launcher.forget", lambda: (self.projects.remove(path), self.fill()), True)):
            item = menu.addAction(str(tr(key)))
            item.setEnabled(able)
            item.triggered.connect(lambda _=False, action=action: action())
        menu.exec(at.toPoint())


class NewProjectPage(QWidget):
    """Шаблон карточкой, название и папка — справа, как в Unity Hub."""
    create_wanted = pyqtSignal(str, str)        # папка нового проекта, шаблон

    def __init__(self):
        super().__init__()
        self.template = "3d_third_person"
        self.cards = {}
        page = QVBoxLayout(self)
        page.setContentsMargins(28, 24, 28, 24)
        page.setSpacing(16)
        page.addWidget(_title("launcher.new"))
        body = QHBoxLayout()
        body.setSpacing(24)
        cards = QWidget()
        grid = QGridLayout(cards)
        grid.setContentsMargins(0, 0, 8, 0)
        grid.setSpacing(12)
        for index, (name, mark) in enumerate(TEMPLATES):
            grid.addWidget(self._card(name, mark), index // 2, index % 2)
        grid.setRowStretch(len(TEMPLATES), 1)
        scroll = QScrollArea()                  # восемь карточек: в невысоком окне листаются, а не сплющиваются
        scroll.setWidget(cards)
        scroll.setWidgetResizable(True)
        scroll.setFrameShape(QScrollArea.Shape.NoFrame)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        body.addWidget(scroll, 3)
        body.addLayout(self._form(), 2)
        page.addLayout(body, 1)
        self._choose("3d_third_person")

    def _card(self, name, mark):
        """Карточка шаблона: крупный значок, название, что внутри (с переносом строк — у кнопки своего переноса нет)."""
        card = QPushButton()
        card.setObjectName("template")
        card.setCheckable(True)
        card.setMinimumSize(200, 190)
        column = QVBoxLayout(card)
        column.setContentsMargins(16, 14, 16, 14)
        column.setSpacing(6)
        for text, style, wrap in ((mark, "font-size: 34px;", False), (tr(f"launcher.template_{name}"), "font-size: 15px; font-weight: 700;", False),
                                  (tr(f"launcher.template_{name}_about"), "", True)):
            label = QLabel()
            call(label.setText, text)
            label.setStyleSheet(f"background: transparent; {style}")
            label.setWordWrap(wrap)
            if wrap:
                label.setObjectName("hint")
            label.setAttribute(Qt.WidgetAttribute.WA_TransparentForMouseEvents)
            column.addWidget(label)
        column.addStretch()
        card.clicked.connect(lambda _=False: self._choose(name))
        self.cards[name] = card
        return card

    def _choose(self, name):
        self.template = name
        for key, card in self.cards.items():
            card.setChecked(key == name)

    def _form(self):
        column = QVBoxLayout()
        form = QFormLayout()
        form.setVerticalSpacing(12)
        self.name = QLineEdit("My Game")
        self.place = QLineEdit(str(_documents()))
        browse = QToolButton()
        browse.setText("…")
        self.place.setCursorPosition(0)             # длинный путь — видно начало
        browse.clicked.connect(self._browse)
        where = QHBoxLayout()
        where.addWidget(self.place, 1)
        where.addWidget(browse)
        for key, field in (("launcher.new_name", self.name), ("launcher.new_where", where)):
            label = QLabel()
            call(label.setText, tr(key))
            form.addRow(label, field)
        self.hint = QLabel()
        self.create = _button("launcher.create", "primary")
        self.hint.setObjectName("hint")
        self.hint.setWordWrap(True)
        for field in (self.name, self.place):
            field.textChanged.connect(lambda _text: self._check())
        self.create.clicked.connect(lambda: self.create_wanted.emit(str(self.folder()), self.template))
        column.addLayout(form)
        column.addWidget(self.hint)
        column.addStretch()
        column.addWidget(self.create)
        self._check()
        return column

    def folder(self):
        return Path(self.place.text().strip()).expanduser() / self.name.text().strip()

    def _check(self):
        """Куда ляжет проект; такая папка уже есть и не пустая — не создавать поверх."""
        name = self.name.text().strip()
        folder = self.folder()
        busy = folder.exists() and any(folder.iterdir()) if name else False
        self.create.setEnabled(bool(name) and bool(self.place.text().strip()) and not busy)
        call(self.hint.setText, tr("launcher.busy") if busy else str(tr("launcher.will_be")).format(path=folder))

    def _browse(self):
        if folder := QFileDialog.getExistingDirectory(self, str(tr("launcher.new_where")), self.place.text()):
            self.place.setText(folder)


def _documents():
    from PyQt6.QtCore import QStandardPaths
    return Path(QStandardPaths.writableLocation(QStandardPaths.StandardLocation.DocumentsLocation) or Path.home())
