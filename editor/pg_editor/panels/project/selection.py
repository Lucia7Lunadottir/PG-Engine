"""Несколько файлов сразу (её просьба 10.12: «нельзя выделить несколько файлов… нельзя редактировать сразу несколько»).

Ctrl — добавить файл, Shift — до этого файла, как в Unity. Выделено больше одного файла — панель говорит picked_many,
и «Свойства» показывают общие поля всех: правка одного поля меняет его у всех выделенных (app/assets.py, open_many).
Копировать, вырезать, удалить и перетащить и так берут всё выделенное (file_ops.py)."""
from PyQt6.QtCore import QObject
from PyQt6.QtWidgets import QAbstractItemView


class FileSelection(QObject):
    def __init__(self, panel):
        super().__init__(panel)
        self.panel = panel

    def attach(self, view):
        view.setSelectionMode(QAbstractItemView.SelectionMode.ExtendedSelection)
        view.clicked.connect(lambda index, v=view: self._clicked(v, index))

    def files(self, view):
        """Выделенные файлы, без папок."""
        return [p for p in self.panel.ops.selected(view) if p.is_file()]

    def _clicked(self, view, index):
        chosen = self.files(view)
        if len(chosen) > 1:
            self.panel.picked_many.emit([str(p) for p in chosen])
        else:
            self.panel.picked.emit(self.panel.model.filePath(index))
