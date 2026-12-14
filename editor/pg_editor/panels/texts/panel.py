"""Окно «Языки»: таблицы переводов игры."""
from PyQt6.QtCore import QItemSelectionModel, Qt, pyqtSignal
from PyQt6.QtWidgets import QAbstractItemView, QComboBox, QHBoxLayout, QInputDialog, QLabel, QLineEdit, QMenu, QPushButton, QSplitter, QTableView, QVBoxLayout, QWidget

from ...core import texts
from ...kit import call, tr
from .model import ALL, MISSING, REPEATED, TextsModel
from .row_editor import RowEditor


class TextsPanel(QWidget):
    new_table = pyqtSignal(str)             # имя
    preview_changed = pyqtSignal(str)       # язык в редакторе; «» — язык игрока

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.model = TextsModel(doc)
        self.row = None
        self.list = QTableView()
        self.side = RowEditor()
        self.status = QLabel()
        self._setup_list()
        split = QSplitter()
        split.addWidget(self.list)
        split.addWidget(self.side)
        split.setStretchFactor(0, 1)
        split.setSizes([900, 320])
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 6)
        column.setSpacing(6)
        column.addLayout(self._bar())
        column.addWidget(split, 1)
        self.status.setObjectName("hint")
        self.status.setContentsMargins(12, 0, 0, 0)
        column.addWidget(self.status)
        self.side.edited.connect(lambda at, value: self.row is not None and self.model.put(self.row, at, value, merge=f"text{self.row}.{at}"))
        doc.changed.connect(lambda section, _ids: section == "texts" and self.refresh())
        self.refresh()

    def _setup_list(self):
        self.list.setModel(self.model)
        self.list.setSelectionBehavior(QAbstractItemView.SelectionBehavior.SelectRows)
        self.list.setWordWrap(False)
        self.list.verticalHeader().hide()
        self.list.verticalHeader().setDefaultSectionSize(28)
        self.list.horizontalHeader().setDefaultSectionSize(190)
        self.list.selectionModel().currentChanged.connect(lambda now, _old: self._pick(now))
        self.list.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.list.customContextMenuRequested.connect(self._row_menu)
        head = self.list.horizontalHeader()
        head.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        head.customContextMenuRequested.connect(self._language_menu)

    def _bar(self):
        bar = QHBoxLayout()
        self.tables = QComboBox()
        self.search = QLineEdit()
        self.filter = QComboBox()
        self.preview = QComboBox()
        bar.setContentsMargins(10, 8, 10, 0)
        bar.setSpacing(8)
        for box, width in ((self.tables, 170), (self.search, 160), (self.filter, 130), (self.preview, 130)):
            box.setMinimumWidth(width)
        self.tables.activated.connect(lambda i: self.open(self.tables.itemData(i)))
        self.search.setClearButtonEnabled(True)
        call(self.search.setPlaceholderText, tr("texts.search"))
        self.search.textChanged.connect(self._search)
        for name in (ALL, MISSING, REPEATED):
            self.filter.addItem(str(tr(f"texts.{name}")), name)
        self.filter.activated.connect(self._filter)
        call(self.preview.setToolTip, tr("texts.preview_tip"))
        self.preview.activated.connect(self._preview)
        bar.addWidget(self.tables)
        bar.addWidget(self._button("texts.new_table", self._new_table))
        bar.addWidget(self.search, 1)
        bar.addWidget(self.filter)
        self.add_key = self._button("texts.new_key", self._new_key)
        self.add_language = self._button("texts.new_language", self._new_language)
        for widget in (self.add_key, self.add_language, self.preview):
            bar.addWidget(widget)
        return bar

    @staticmethod
    def _button(key, run):
        button = QPushButton()
        call(button.setText, tr(key))
        button.clicked.connect(lambda _=False: run())
        return button

    # --- что показано ------------------------------------------------------------------
    def open(self, file):
        self.model.file = file
        self.row = None
        self.refresh()

    def refresh(self):
        tables = self.doc.data["texts"]
        if self.model.file not in tables:
            self.model.file = next(iter(tables), "")
            self.row = None
        if [self.tables.itemData(i) for i in range(self.tables.count())] != list(tables):
            self.tables.clear()
            for file in tables:
                self.tables.addItem(file.rpartition("/")[2].rpartition(".")[0], file)
        self.tables.setCurrentIndex(max(0, self.tables.findData(self.model.file)))
        self._fill_preview(texts.languages(tables))
        for button in (self.add_key, self.add_language):
            button.setEnabled(bool(tables))
        place = self.list.verticalScrollBar().value(), self.list.currentIndex().column()
        self.model.refresh()
        self._restore(*place)
        rows = self.model.table["rows"]
        empty = sum(1 for r in rows for v in r[1:] if not v)
        self.status.setText(str(tr("texts.status", len(rows), empty)) if tables else str(tr("texts.none")))

    def _restore(self, scroll, column):
        """Таблица перечитана: выделение и прокрутка на месте."""
        if self.row in self.model.shown:
            index = self.model.index(self.model.shown.index(self.row), max(0, min(column, self.model.columnCount() - 1)))
            self.list.selectionModel().setCurrentIndex(index, QItemSelectionModel.SelectionFlag.ClearAndSelect | QItemSelectionModel.SelectionFlag.Rows)
        self.list.verticalScrollBar().setValue(scroll)
        self._show_row()

    def _show_row(self):
        rows = self.model.table["rows"]
        self.side.show_row(self.model.table["languages"], rows[self.row] if self.row is not None and self.row < len(rows) else None)

    def _pick(self, index):
        if index.isValid():
            self.row = self.model.shown[index.row()]
            self._show_row()

    def _search(self, text):
        self.model.search = text
        self.refresh()

    def _filter(self, index):
        self.model.filter = self.filter.itemData(index)
        self.refresh()

    def show_key(self, key):
        """Открыть таблицу, где лежит ключ, и выбрать его."""
        if found := texts.find(self.doc.data["texts"], key):
            self.search.clear()
            self.model.file, self.row = found
            self.model.filter = ALL
            self.filter.setCurrentIndex(0)
            self.refresh()
            self.list.scrollTo(self.list.currentIndex())

    # --- язык в редакторе -------------------------------------------------------------------
    def _fill_preview(self, languages):
        wanted = ["", *languages]
        if [self.preview.itemData(i) for i in range(self.preview.count())] != wanted:
            self.preview.clear()
            for name in wanted:
                self.preview.addItem(name or str(tr("texts.preview")), name)
        self.preview.setCurrentIndex(max(0, self.preview.findData(self.doc.language)))

    def _preview(self, index):
        self.preview_changed.emit(self.preview.itemData(index))

    # --- правки -------------------------------------------------------------------------------
    def _ask(self, title, hint):
        name, ok = QInputDialog.getText(self, str(tr(title)), str(tr(hint)))
        return name.strip() if ok else ""

    def _edit(self, table):
        self.doc.edit("texts.change", "texts", {self.model.file: table})

    def _new_table(self):
        if name := self._ask("texts.new_table", "texts.table_name"):
            self.new_table.emit(name)

    def _new_key(self):
        if name := self._ask("texts.new_key", "texts.key_name"):
            self.create_key(name)

    def create_key(self, key):
        """Ключ с таким именем уже есть — просто показать его."""
        tables = self.doc.data["texts"]
        if tables and not texts.find(tables, key):
            self._edit(texts.with_key(self.model.table, key)[0])
        self.show_key(key)

    def _new_language(self):
        if name := self._ask("texts.new_language", "texts.language_name"):
            self._edit(texts.with_language(self.model.table, name))

    def _row_menu(self, at):
        rows = {self.model.shown[i.row()] for i in self.list.selectionModel().selectedRows()}
        if rows:
            menu = QMenu(self)
            menu.addAction(str(tr("texts.remove_key"))).triggered.connect(lambda: self.remove(rows))
            menu.popup(self.list.viewport().mapToGlobal(at))

    def remove(self, rows):
        self.row = None
        self._edit(texts.without(self.model.table, rows))

    def _language_menu(self, at):
        column = self.list.horizontalHeader().logicalIndexAt(at)
        if column > 0:
            name = self.model.table["languages"][column - 1]
            menu = QMenu(self)
            menu.addAction(f"{tr('texts.remove_language')} {name}").triggered.connect(lambda: self._edit(texts.without_language(self.model.table, name)))
            menu.popup(self.list.horizontalHeader().mapToGlobal(at))
