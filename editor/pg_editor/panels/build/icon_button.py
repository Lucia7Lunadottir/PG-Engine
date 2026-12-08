"""Значок игры: щёлкнуть и выбрать картинку проекта, или бросить её сюда."""
from pathlib import Path

from PyQt6.QtCore import QSize, Qt, pyqtSignal
from PyQt6.QtGui import QIcon, QPixmap
from PyQt6.QtWidgets import QFileDialog, QMenu, QToolButton

from ...kit import call, tr
from ...widgets.icons import set_icon

SIDE = 96


class IconButton(QToolButton):
    edited = pyqtSignal(str)

    def __init__(self, project, file):
        super().__init__()
        self.project, self.file = Path(project), file
        self.setFixedSize(SIDE + 16, SIDE + 16)
        self.setAcceptDrops(True)
        call(self.setToolTip, tr("build.icon"))
        self.clicked.connect(self._choose)
        self._show()

    def _show(self):
        picture = QPixmap(str(self.project / self.file)) if self.file else QPixmap()
        self.setIconSize(QSize(SIDE, SIDE) if not picture.isNull() else QSize(SIDE // 2, SIDE // 2))
        if picture.isNull():
            set_icon(self, "image")
        else:
            self.setIcon(QIcon(picture.scaled(SIDE, SIDE, Qt.AspectRatioMode.KeepAspectRatio, Qt.TransformationMode.SmoothTransformation)))

    def use(self, path):
        """Картинка должна лежать в проекте: иначе на другом компьютере её не найти."""
        path = Path(path).resolve()
        if path.suffix.lower() != ".png" or not path.is_relative_to(self.project.resolve()):
            return False
        self.file = path.relative_to(self.project.resolve()).as_posix()
        self._show()
        self.edited.emit(self.file)
        return True

    def clear(self):
        self.file = ""
        self._show()
        self.edited.emit("")

    def _choose(self):
        path, _ = QFileDialog.getOpenFileName(self, str(tr("build.icon")), str(self.project), "PNG (*.png)")
        if path:
            self.use(path)

    def contextMenuEvent(self, e):
        if self.file:
            menu = QMenu(self)
            menu.addAction(str(tr("build.icon_clear")), self.clear)
            menu.popup(e.globalPos())

    def dragEnterEvent(self, e):
        e.setAccepted(any(u.toLocalFile().lower().endswith(".png") for u in e.mimeData().urls()))

    def dropEvent(self, e):
        for url in e.mimeData().urls():
            if self.use(url.toLocalFile()):
                e.setDropAction(Qt.DropAction.CopyAction)
                return e.accept()
