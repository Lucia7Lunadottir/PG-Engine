"""Связывает окно «Языки» (оно на C#: engine/src/PG.Editor/Texts) с редактором: какая таблица переводов открыта, какой
ключ выбран — и что окну показать. Таблицы лежат в документе (раздел «texts», core/texts.py): правки отменяются Ctrl+Z.
Поиск и фильтр — в самом окне. Команды для окна — app/remote_texts.py; файлы CSV и игра — app/texts.py."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import texts
from .window_place import WindowPlace


class TextsLink(QObject):
    new_table = pyqtSignal(str)             # имя
    preview_changed = pyqtSignal(str)       # язык в редакторе; «» — язык игрока
    changed = pyqtSignal()                  # окну — перечитать

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.file = ""
        self.row = None                     # выбранная строка открытой таблицы
        self.revealed = 0                   # растёт, когда ключ просят показать: окно снимает поиск и прокручивает к нему
        self.host = WindowPlace()
        doc.changed.connect(lambda section, _ids: section == "texts" and self.refresh())

    @property
    def tables(self):
        return self.doc.data["texts"]

    @property
    def table(self):
        return self.tables.get(self.file) or texts.empty(())

    # --- что показано ------------------------------------------------------------------
    def open(self, file):
        self.file = file
        self.row = None
        self.refresh()

    def refresh(self):
        if self.file not in self.tables:
            self.file = next(iter(self.tables), "")
            self.row = None
        if self.row is not None and self.row >= len(self.table["rows"]):
            self.row = None
        self.changed.emit()

    def pick(self, row):
        """Выбрали строку: справа — этот ключ на всех языках."""
        self.row = row if row is not None and 0 <= row < len(self.table["rows"]) else None
        self.changed.emit()

    def show_key(self, key):
        """Открыть таблицу, где лежит ключ, и выбрать его."""
        if found := texts.find(self.tables, key):
            self.file, self.row = found
            self.revealed += 1
            self.refresh()

    def state(self):
        """Всё, что показывает окно: таблицы, открытая — целиком, повторы ключей, языки для «языка игрока»."""
        tables = self.tables
        table = self.table
        return {"tables": [[file, file.rpartition("/")[2].rpartition(".")[0]] for file in tables], "file": self.file,
                "languages": list(table["languages"]), "rows": table["rows"], "twice": sorted(texts.repeated(tables)),
                "row": -1 if self.row is None else self.row, "revealed": self.revealed,
                "preview": ["", *texts.languages(tables)], "language": self.doc.language}

    # --- правки -------------------------------------------------------------------------------
    def edit(self, table):
        self.doc.edit("texts.change", "texts", {self.file: table})

    def put(self, row, column, value, merge=None):
        """Вписать в ячейку. Ключ (столбец 0) пустым не бывает. True — записано."""
        value = value.strip() if column == 0 else value
        rows = self.table["rows"]
        if not 0 <= row < len(rows) or not 0 <= column < len(rows[row]):
            return False
        if column == 0 and not value or value == rows[row][column]:
            return False
        self.doc.edit("texts.change", "texts", {self.file: texts.with_cell(self.table, row, column, value)}, merge=merge)
        return True

    def create_key(self, key):
        """Ключ с таким именем уже есть — просто показать его."""
        if self.tables and not texts.find(self.tables, key):
            self.edit(texts.with_key(self.table, key)[0])
        self.show_key(key)

    def add_language(self, name):
        self.edit(texts.with_language(self.table, name))

    def remove_language(self, name):
        self.edit(texts.without_language(self.table, name))

    def remove(self, rows):
        self.row = None
        self.edit(texts.without(self.table, set(rows)))
