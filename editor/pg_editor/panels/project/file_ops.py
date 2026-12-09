"""Копировать, вырезать, вставить, удалить и переложить мышью в «Проекте».

Переложили файл или папку — сигнал moved(прежний путь, новый): app/renames.py везёт паспорт и исправляет ссылки,
как при переименовании. Копия получает свой паспорт (новый номер), а не чужой. Удаление — в корзину, с вопросом.
"""
from pathlib import Path
import shutil

from PyQt6.QtCore import QFile, QMimeData, QObject, Qt, QUrl, pyqtSignal
from PyQt6.QtGui import QGuiApplication, QKeySequence, QShortcut
from PyQt6.QtWidgets import QMessageBox

from ...core import asset_meta
from ...kit import tr

PASSPORT = asset_meta.SUFFIX


def free_path(folder, name, suffix=""):
    """Имя, которого ещё нет: «Папка», «Папка 2», «Папка 3»…"""
    path, number = Path(folder) / f"{name}{suffix}", 2
    while path.exists():
        path, number = Path(folder) / f"{name} {number}{suffix}", number + 1
    return path


class FileOps(QObject):
    moved = pyqtSignal(str, str)            # прежний путь, новый (полные)
    failed = pyqtSignal(str)

    def __init__(self, panel):
        super().__init__(panel)
        self.panel, self.cut_paths = panel, []

    # --- что выделено ----------------------------------------------------------------
    def selected(self, view):
        model = self.panel.model
        return [Path(model.filePath(i)) for i in view.selectionModel().selectedIndexes() if i.column() == 0]

    def attach(self, view):
        """Ctrl+C, Ctrl+X, Ctrl+V и Delete в этом виде файлов."""
        for keys, act in ((QKeySequence.StandardKey.Copy, lambda: self.copy(self.selected(view))),
                          (QKeySequence.StandardKey.Cut, lambda: self.cut(self.selected(view))),
                          (QKeySequence.StandardKey.Paste, lambda: self.paste(self.panel.folder_of(view))),
                          (QKeySequence.StandardKey.Delete, lambda: self.delete(self.selected(view)))):
            shortcut = QShortcut(keys, view)
            shortcut.setContext(Qt.ShortcutContext.WidgetWithChildrenShortcut)
            shortcut.activated.connect(act)

    def fill_menu(self, menu, view, folder):
        chosen = self.selected(view)
        menu.addSeparator()
        for key, act, on in (("edit.copy", lambda: self.copy(chosen), bool(chosen)), ("edit.cut", lambda: self.cut(chosen), bool(chosen)),
                             ("edit.paste", lambda: self.paste(folder), self.can_paste()), ("edit.delete", lambda: self.delete(chosen), bool(chosen))):
            menu.addAction(str(tr(key)), act).setEnabled(on)

    # --- буфер обмена: и для файлового менеджера тоже -------------------------------------------------
    def copy(self, paths):
        self.cut_paths = []
        self._clipboard(paths)

    def cut(self, paths):
        self.cut_paths = [Path(p) for p in paths]
        self._clipboard(paths)

    @staticmethod
    def _clipboard(paths):
        mime = QMimeData()
        mime.setUrls([QUrl.fromLocalFile(str(p)) for p in paths])
        QGuiApplication.clipboard().setMimeData(mime)

    @staticmethod
    def _held():
        mime = QGuiApplication.clipboard().mimeData()
        return [Path(u.toLocalFile()) for u in mime.urls() if u.isLocalFile()] if mime else []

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
        paths = [Path(p) for p in paths if not str(p).endswith(PASSPORT)]
        if not paths:
            return
        names = "\n".join(p.name for p in paths[:10]) + ("\n…" if len(paths) > 10 else "")
        if QMessageBox.question(self.panel, "PG Engine", f"{tr('project.delete_ask')}\n\n{names}") != QMessageBox.StandardButton.Yes:
            return
        for path in paths:
            for one in (path, Path(f"{path}{PASSPORT}")):
                if one.exists() and not QFile.moveToTrash(str(one))[0]:
                    self.failed.emit(f"{tr('project.delete_failed')} {one}")
