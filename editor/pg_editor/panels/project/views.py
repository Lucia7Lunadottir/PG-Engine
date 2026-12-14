"""Как видны файлы проекта: плиткой. И переименование прямо на месте."""
from pathlib import Path

from PyQt6 import sip
from PyQt6.QtCore import Qt, QTimer, pyqtSignal
from PyQt6.QtWidgets import QListView, QStyleOptionViewItem

from .drop_mark import MarkingDelegate


class TileView(QListView):
    """Ровная сетка. Это список с переносом, а не «значки» Qt: у тех каждый файл можно утащить со своего места."""

    def __init__(self):
        super().__init__()
        self.setViewMode(QListView.ViewMode.ListMode)
        self.setFlow(QListView.Flow.LeftToRight)
        self.setWrapping(True)
        self.setResizeMode(QListView.ResizeMode.Adjust)
        self.setMovement(QListView.Movement.Static)
        self.setUniformItemSizes(True)
        self.setWordWrap(True)
        self.setTextElideMode(Qt.TextElideMode.ElideMiddle)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)

    def initViewItemOption(self, option):
        super().initViewItemOption(option)
        option.decorationPosition = QStyleOptionViewItem.Position.Top
        option.decorationAlignment = Qt.AlignmentFlag.AlignCenter
        option.displayAlignment = Qt.AlignmentFlag.AlignHCenter | Qt.AlignmentFlag.AlignTop


class RenameDelegate(MarkingDelegate):
    """Переименование: выделено только имя, расширение само не потеряется. И рамка папки под перетаскиванием."""
    finished = pyqtSignal()

    def __init__(self, parent, mark):
        super().__init__(parent, mark)
        self.closeEditor.connect(lambda *_: self.finished.emit())

    def sizeHint(self, option, index):
        """Плитка — ровно клетка сетки. Иначе Qt (setUniformItemSizes) берёт размер одной плитки по её имени в строку
        и значку на тот момент: длинное имя раздвигало все плитки поверх соседей, а после крупных миниатюр
        под имя не оставалось места, и имена пропадали совсем (её «панель проекта перестаёт показывать имена»)."""
        grid = self.view.gridSize() if isinstance(self.view, TileView) else None
        return grid if grid and grid.isValid() else super().sizeHint(option, index)

    def setEditorData(self, editor, index):
        super().setEditorData(editor, index)
        info = index.model().fileInfo(index)
        length = len(editor.text()) if info.isDir() else len(Path(editor.text()).stem)
        QTimer.singleShot(0, lambda: sip.isdeleted(editor) or editor.setSelection(0, length))       # Qt выделяет всё уже после нас

    def setModelData(self, editor, model, index):
        old = Path(model.fileName(index))
        new = editor.text().strip()
        if not new or "/" in new:
            return
        if not model.isDir(index) and old.suffix and Path(new).suffix.lower() != old.suffix.lower():
            new += old.suffix
        model.setData(index, new)
