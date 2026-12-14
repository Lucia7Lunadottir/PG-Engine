"""Ссылки в новых «Свойствах» — редакторами старых (её 10.12: «нет превью материалов, нет панели поиска»): файл с шариком
материала или картинкой, «Нет (файл)», ⊙ — окно выбора с поиском, перетаскивание из «Проекта»; объект сцены — так же.
И шарик-превью в заголовке карточки материала. Им нужен «context» старых «Свойств» (документ, папка проекта)."""
import json
from pathlib import Path

from PyQt6.QtCore import QFileInfo, QSize, pyqtSignal
from PyQt6.QtWidgets import QLabel, QVBoxLayout, QWidget

from ...core.schema import Field
from ...widgets.anchor_button import AnchorButton
from ..inspector.sound_view import Wave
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


class Points(Kind):
    """Кривая и градиент: редактор старых «Свойств» (точки тянутся мышью, окно побольше). Точки — JSON в value элемента;
    правка уходит обратно целым списком, одна отмена."""
    def make(self, name, tell, view):
        box = QWidget()
        column = QVBoxLayout(box)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(4)
        made = Made(name, box)
        made.title = QLabel()
        made.editor = EDITORS[name](Field("value", name, []))
        made.editor.attach(getattr(view, "context", None))
        made.editor.edited.connect(lambda keys: tell("set", value=json.dumps(keys)))
        column.addWidget(made.title)
        column.addWidget(made.editor)
        return made

    def show(self, made, node, a):
        made.title.setText(a.get("title", ""))
        try:
            keys = json.loads(a.get("value", "") or "[]")
        except ValueError:
            return
        made.editor.set_value(keys)


class Anchors(Kind):
    """Якоря RectTransform: кнопка с сеткой 4×4, как в старых «Свойствах»; с Alt элемент прижимается к якорям."""
    def make(self, name, tell, view):
        button = AnchorButton()
        button.chosen.connect(lambda across, down, snap: tell("set", value=f"{across},{down},{str(snap).lower()}"))
        return Made(name, button)

    def show(self, made, node, a):
        across, down, *_ = [*a.get("value", "").split(","), "", ""]        # «Left,Top»; сразу после выбора — ещё и «,true»
        made.widget.show_anchors(across or None, down or None)


class _Wave(Wave):
    """Волна старых «Свойств»; метки петли сообщают, где их отпустили (пока тянут — только рисуются)."""
    released = pyqtSignal(float, float)

    def mouseReleaseEvent(self, e):
        grabbed = self.grab is not None and self.loop
        super().mouseReleaseEvent(e)
        if grabbed:
            self.released.emit(*self.loop)


class Waves(Kind):
    """Волна звука: щелчок — слушать с этого места, метки петли тянутся мышью; видно, где сейчас играет."""
    def make(self, name, tell, view):
        wave = _Wave()
        wave.sought.connect(lambda part: tell("set", value=f"seek {part:.5f}"))
        wave.released.connect(lambda a, b: tell("set", value=f"loop {a:.5f} {b:.5f}"))
        return Made(name, wave)

    def show(self, made, node, a):
        try:
            shown = json.loads(a.get("value", "") or "{}")
        except ValueError:
            return                              # сразу после щелчка value — само сообщение: ждём следующую картину
        wave = made.widget
        wave.peaks = shown.get("peaks", [])
        if wave.grab is None:                   # метки тянут прямо сейчас — не сбивать
            wave.loop = tuple(shown["loop"]) if len(shown.get("loop", ())) == 2 else None
        wave.part = shown.get("part", 0.0)
        wave.update()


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


REF_KINDS = {"file": Reference(), "entity": Reference(), "ball": Ball(), "ramp": Points(), "gradient": Points(), "anchors": Anchors(), "wave": Waves()}
