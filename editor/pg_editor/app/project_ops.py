"""Копировать, вырезать, вставить, удалить и переложить файлы в «Проекте».

Переложили файл или папку — сигнал moved(прежний путь, новый): app/renames.py везёт паспорт и исправляет ссылки,
как при переименовании. Копия получает свой паспорт (новый номер), а не чужой. Удаление — в корзину, с вопросом.
Само окно «Проект» — на C# (engine/src/PG.Editor/ProjectFiles): что выделено и куда вставить, говорит связка (app/project_link.py)."""
from pathlib import Path
import shutil

from PyQt6.QtCore import QFile, QMimeData, QObject, QUrl, pyqtSignal
from PyQt6.QtGui import QGuiApplication
from PyQt6.QtWidgets import QMessageBox

from ..core.assets import asset_meta
from ..core.free_name import free_path
from ..kit import tr

PASSPORT = asset_meta.SUFFIX


class FileOps(QObject):
    moved = pyqtSignal(str, str)            # прежний путь, новый (полные)
    deleted = pyqtSignal(str)               # файл ушёл в корзину (полный путь): кто от него зависел — следом
    failed = pyqtSignal(str)

    def __init__(self, parent):
        super().__init__(parent)
        self.asker = parent                 # над каким окном показать вопрос «удалить?»
        self.cut_paths = []

    # --- буфер обмена: и для файлового менеджера тоже -------------------------------------------------
    def copy(self, paths):
        self.cut_paths = []
        self._clipboard(paths)

    def cut(self, paths):
        self.cut_paths = [Path(path) for path in paths]
        self._clipboard(paths)

    @staticmethod
    def _clipboard(paths):
        mime = QMimeData()
        mime.setUrls([QUrl.fromLocalFile(str(path)) for path in paths])
        QGuiApplication.clipboard().setMimeData(mime)

    @staticmethod
    def _held():
        mime = QGuiApplication.clipboard().mimeData()
        return [Path(url.toLocalFile()) for url in mime.urls() if url.isLocalFile()] if mime else []

    def can_paste(self):
        return bool(self._held())

    def paste(self, folder):
        paths = self._held()
        if not paths or folder is None:
            return
        if self.cut_paths and set(self.cut_paths) == set(paths):
            self.cut_paths = []
            self.move(paths, folder)
        else:
            for path in paths:
                self._copy_one(path, Path(folder))

    # --- сами действия -----------------------------------------------------------------
    def move(self, paths, folder):
        """Переложить в папку. Саму в себя и на то же место — нельзя."""
        folder = Path(folder)
        for path in map(Path, paths):
            if path.parent == folder or folder == path or folder.is_relative_to(path) or path.name.endswith(PASSPORT):
                continue
            target = free_path(folder, path.stem if path.is_file() else path.name, path.suffix if path.is_file() else "")
            try:
                path.rename(target)
            except OSError as error:
                self.failed.emit(str(error))
                continue
            self.moved.emit(str(path), str(target))

    def _copy_one(self, path, folder):
        if path.name.endswith(PASSPORT) or folder == path or folder.is_relative_to(path):
            return
        target = free_path(folder, path.stem if path.is_file() else path.name, path.suffix if path.is_file() else "")
        try:
            if path.is_dir():
                shutil.copytree(path, target)
                for passport in target.rglob(f"*{PASSPORT}"):            # у копий будут свои номера, не чужие
                    passport.unlink()
            else:
                shutil.copy2(path, target)
        except OSError as error:
            self.failed.emit(str(error))

    def delete(self, paths):
        """В корзину, вместе с паспортами; сначала спросить."""
        paths = [Path(path) for path in paths if not str(path).endswith(PASSPORT)]
        if not paths:
            return
        names = "\n".join(path.name for path in paths[:10]) + ("\n…" if len(paths) > 10 else "")
        owner = self.asker if hasattr(self.asker, "isWidgetType") and self.asker.isWidgetType() else None
        if QMessageBox.question(owner, "PG Engine", f"{tr('project.delete_ask')}\n\n{names}") != QMessageBox.StandardButton.Yes:
            return
        for path in paths:
            for one in (path, Path(f"{path}{PASSPORT}")):
                if one.exists() and not QFile.moveToTrash(str(one))[0]:
                    self.failed.emit(f"{tr('project.delete_failed')} {one}")
            if not path.exists():
                self.deleted.emit(str(path))
