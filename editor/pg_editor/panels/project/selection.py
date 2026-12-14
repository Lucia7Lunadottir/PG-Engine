"""Несколько файлов сразу (её просьба 10.12: «нельзя выделить несколько файлов… нельзя редактировать сразу несколько»).

Ctrl — добавить файл, Shift — до этого файла, рамкой мышью, Ctrl+A — все, как в Unity. Выделено больше одного файла — панель говорит picked_many,
и «Свойства» показывают общие поля всех: правка одного поля меняет его у всех выделенных (app/assets.py, open_many).
Копировать, вырезать, удалить и перетащить и так берут всё выделенное (file_ops.py)."""
from PyQt6 import sip
from PyQt6.QtCore import QObject, QTimer
from PyQt6.QtWidgets import QAbstractItemView


class FileSelection(QObject):
    def __init__(self, panel):
        super().__init__(panel)
        self.panel = panel
        self.shown = []

    def attach(self, view):
        view.setSelectionMode(QAbstractItemView.SelectionMode.ExtendedSelection)
        view.clicked.connect(lambda index, v=view: self._clicked(v, index))
        # не только щелчок: Shift, рамка и Ctrl+A меняют выделение без него (её 11.12: «множественное редактирование не работает»)
        view.selectionModel().selectionChanged.connect(lambda *_a, v=view: QTimer.singleShot(0, lambda: sip.isdeleted(v) or self._changed(v)))

    def files(self, view):
        """Выделенные файлы, без папок."""
        return [p for p in self.panel.ops.selected(view) if p.is_file()]

    def _clicked(self, view, index):
        chosen = self.files(view)
        if len(chosen) > 1:
            self.shown = chosen
            self.panel.picked_many.emit([str(p) for p in chosen])
        else:
            self.panel.picked.emit(self.panel.model.filePath(index))

    def _changed(self, view):
        chosen = self.files(view)
        if len(chosen) > 1 and chosen != self.shown:
            self.shown = chosen
            self.panel.picked_many.emit([str(p) for p in chosen])
        elif len(chosen) <= 1:
            self.shown = []

