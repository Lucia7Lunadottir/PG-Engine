"""Ссылки в новых «Свойствах» — редакторами старых (её 10.12: «нет превью материалов, нет панели поиска»): файл с шариком
материала или картинкой, «Нет (файл)», ⊙ — окно выбора с поиском, перетаскивание из «Проекта»; объект сцены — так же.
И шарик-превью в заголовке карточки материала. Им нужен «context» старых «Свойств» (документ, папка проекта)."""
from pathlib import Path

from PyQt6.QtCore import QFileInfo, QSize
from PyQt6.QtWidgets import QLabel, QWidget

from ...core.schema import Field
from ...widgets.fields import EDITORS
from ...widgets.thumbnails import Thumbnails
from .widget_kinds import Kind, Made

BALL = QSize(36, 36)


class Reference(Kind):
    def make(self, name, tell, view):
        made = Made(name, QWidget())
        made.tell = tell
        made.view = view
        made.editor = None
        return made

    def show(self, made, node, a):
        accept = tuple(e for e in a.get("accept", "").split(",") if e)
        if made.editor is None:             # расширения приходят с элементом: редактор строится при первом показе
            field = Field("value", made.kind, "", options=accept)
            made.editor = EDITORS[made.kind](field)
            made.editor.attach(getattr(made.view, "context", None))
            made.editor.edited.connect(lambda value: made.tell("set", value=value or ""))
            made.widget = made.editor
        made.editor.set_value(a.get("value", "") or "")


class Ball(Kind):
    """Шарик материала: картинку рисует движок (Thumbnails), как в старых «Свойствах»."""
    def make(self, name, tell, view):
        label = QLabel()
        label.setFixedSize(BALL)
        made = Made(name, label)
        made.view = view
        made.pictures = Thumbnails(label)
        made.key = ""
        made.pictures.ready.connect(lambda _path: self._paint(made))
        return made

    def show(self, made, node, a):
        made.key = a.get("title", "")
        self._paint(made)

    @staticmethod
    def _paint(made):
        project = getattr(getattr(made.view, "context", None), "project", None)
        if not project or not made.key:
            return
        icon = made.pictures.icon(QFileInfo(str(Path(project) / made.key)))
        if icon:
            made.widget.setPixmap(icon.pixmap(BALL))


REF_KINDS = {"file": Reference(), "entity": Reference(), "ball": Ball()}
