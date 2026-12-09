"""Папки проекта слева и модель файлов."""
from pathlib import Path

from PyQt6.QtCore import QDir, QSize, Qt, pyqtSignal
from PyQt6.QtGui import QFileSystemModel
from PyQt6.QtWidgets import QTreeView

from ...widgets.icons import on_theme
from ...widgets.file_icons import FileIcons


OWN = (".cs", ".pgmat", ".pgshader", ".pgsl", ".pgvfx", ".pgscene", ".pgprefab", ".pganim", ".anim", ".pgcontroller", ".pgpanel", ".pgtimeline")     # вид понятен по значку, расширение не нужно


class ProjectModel(QFileSystemModel):
    """Файлы проекта. Миниатюры приходят позже, чем сам файл."""

    renaming = False

    def __init__(self, parent=None):
        super().__init__(parent)
        # в папку положили первый файл или убрали последний — у неё другой значок
        self.rowsInserted.connect(lambda parent, *_: parent.isValid() and self.refresh_icon(parent))
        self.rowsRemoved.connect(lambda parent, *_: parent.isValid() and self.refresh_icon(parent))

    def setData(self, index, value, role=Qt.ItemDataRole.EditRole):
        """Переименовать. Старое имя Qt спрашивает у data(), а мы там прячем расширение: файл бы не нашёлся."""
        self.renaming = True
        try:
            return super().setData(index, value, role)
        finally:
            self.renaming = False

    def refresh_icon(self, index):
        self.dataChanged.emit(index, index, [Qt.ItemDataRole.DecorationRole])

    def data(self, index, role=Qt.ItemDataRole.DisplayRole):
        if role == Qt.ItemDataRole.DecorationRole and index.column() == 0 and self.iconProvider():
            return self.iconProvider().icon(self.fileInfo(index))
        text = super().data(index, role)
        if not self.renaming and role == Qt.ItemDataRole.DisplayRole and index.column() == 0 and isinstance(text, str) and text.endswith(OWN):
            return text.rsplit(".", 1)[0]
        return text


class FolderTree(QTreeView):
    entered = pyqtSignal(object)

    def __init__(self):
        super().__init__()
        self.files = QFileSystemModel(self)
        self.files.setFilter(QDir.Filter.Dirs | QDir.Filter.NoDotAndDotDot)
        self._icons()
        on_theme(self, lambda me: me._icons())
        self.setModel(self.files)
        self.setHeaderHidden(True)
        self.setIndentation(14)
        self.setIconSize(QSize(16, 16))
        for column in (1, 2, 3):
            self.hideColumn(column)
        self.clicked.connect(lambda index: self.entered.emit(Path(self.files.filePath(index))))

    def _icons(self):
        self.icons = FileIcons()
        self.files.setIconProvider(self.icons)

    def set_root(self, root):
        """Сама папка проекта — первая строка, внутри неё остальные."""
        self.files.setRootPath(str(root.parent))
        self.setRootIndex(self.files.index(str(root)))

    def show_folder(self, folder):
        index = self.files.index(str(folder))
        self.setCurrentIndex(index)
        self.scrollTo(index)
