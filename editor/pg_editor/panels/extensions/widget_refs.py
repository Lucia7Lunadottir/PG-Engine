"""Ссылки в новых «Свойствах» — редакторами старых (её 10.12: «нет превью материалов, нет панели поиска»): файл с шариком
материала или картинкой, «Нет (файл)», ⊙ — окно выбора с поиском, перетаскивание из «Проекта»; объект сцены — так же.
И шарик-превью в заголовке карточки материала. Им нужен «context» старых «Свойств» (документ, папка проекта)."""
import json
from pathlib import Path

from PyQt6.QtCore import QFileInfo, QSize, Qt, pyqtSignal
from PyQt6.QtGui import QColor, QIcon, QPainter, QPixmap
from PyQt6.QtWidgets import QLabel, QMenu, QPushButton, QToolButton, QVBoxLayout, QWidget

from ...core import schema
from ...core.schema import Field
from ...kit import call, tr
from ...widgets.add_component import AddComponentPopup
from ...widgets.anchor_button import AnchorButton
from ...widgets.sound_wave import Wave
from ...widgets.checkers import SIDE, checkers
from ...widgets.fields import EDITORS
from ...widgets.thumbnails import Thumbnails
from ...widgets.search_combo import SearchCombo
from .widget_kinds import Kind, Made, Select
from .widget_look import _text

BALL = QSize(36, 36)
ENTITY_MARK = "  #"          # так поле объекта на C# (ObjectField) пишет строку списка: «Имя  #номер»


class Reference(Kind):
    def make(self, name, tell, view):
        made = Made(name, QWidget())
        made.tell = tell
        made.view = view
        made.editor = None
        return made

    def show(self, made, node, attributes):
        accept = tuple(part for part in attributes.get("accept", "").split(",") if part)
        if made.editor is None:             # расширения приходят с элементом: редактор строится при первом показе
            field = Field("value", made.kind, "", options=accept)
            made.editor = EDITORS[made.kind](field)
            made.editor.attach(getattr(made.view, "context", None))
            made.editor.edited.connect(lambda value: made.tell("set", value=self.said(made, value or "")))
            made.widget = made.editor
        made.options = attributes.get("options", "").split("\n")
        made.editor.set_value(self.shown(made, attributes.get("value", "") or ""))

    @staticmethod
    def shown(made, value):
        """Что показать редактору Qt. Файл — как есть. Объект в окне на C# записан строкой списка «Имя  #номер»
        («—» — никто), а редактору нужен номер."""
        if made.kind != "entity":
            return value
        return value.rsplit(ENTITY_MARK, 1)[1] if ENTITY_MARK in value else ""

    @staticmethod
    def said(made, value):
        """Что сказать окну на C#: у объекта — его строку списка (по номеру), «—» — ссылку очистили."""
        if made.kind != "entity":
            return value
        if not value:
            return "—"
        return next((option for option in made.options if option.endswith(ENTITY_MARK + value)), "—")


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

    def show(self, made, node, attributes):
        made.title.setText(attributes.get("title", ""))
        try:
            keys = json.loads(attributes.get("value", "") or "[]")
        except ValueError:
            return
        made.editor.set_value(keys)


class Anchors(Kind):
    """Якоря RectTransform: кнопка с сеткой 4×4, как в старых «Свойствах»; с Alt элемент прижимается к якорям."""
    def make(self, name, tell, view):
        button = AnchorButton()
        button.chosen.connect(lambda across, down, snap: tell("set", value=f"{across},{down},{str(snap).lower()}"))
        return Made(name, button)

    def show(self, made, node, attributes):
        across, down, *_ = [*attributes.get("value", "").split(","), "", ""]        # «Left,Top»; сразу после выбора — ещё и «,true»
        made.widget.show_anchors(across or None, down or None)


class _Wave(Wave):
    """Волна старых «Свойств»; метки петли сообщают, где их отпустили (пока тянут — только рисуются)."""
    released = pyqtSignal(float, float)

    def mouseReleaseEvent(self, event):
        grabbed = self.grab is not None and self.loop
        super().mouseReleaseEvent(event)
        if grabbed:
            self.released.emit(*self.loop)


class Waves(Kind):
    """Волна звука: щелчок — слушать с этого места, метки петли тянутся мышью; видно, где сейчас играет."""
    def make(self, name, tell, view):
        wave = _Wave()
        wave.sought.connect(lambda part: tell("set", value=f"seek {part:.5f}"))
        wave.released.connect(lambda loop_start, loop_end: tell("set", value=f"loop {loop_start:.5f} {loop_end:.5f}"))
        return Made(name, wave)

    def show(self, made, node, attributes):
        try:
            shown = json.loads(attributes.get("value", "") or "{}")
        except ValueError:
            return                              # сразу после щелчка value — само сообщение: ждём следующую картину
        wave = made.widget
        wave.peaks = shown.get("peaks", [])
        if wave.grab is None:                   # метки тянут прямо сейчас — не сбивать
            wave.loop = tuple(shown["loop"]) if len(shown.get("loop", ())) == 2 else None
        wave.part = shown.get("part", 0.0)
        wave.update()


class Swatch(Kind):
    """Слой Terrain в палитре: плитка цвета слоя (или его картинка) и подпись; выбранный — нажат."""
    SIZE = QSize(44, 44)

    def make(self, name, tell, view):
        button = QToolButton()
        button.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextUnderIcon)
        button.setIconSize(self.SIZE)
        button.setCheckable(True)
        button.clicked.connect(lambda _=False: tell("press"))
        made = Made(name, button)
        made.view = view
        made.pictures = Thumbnails(button)
        made.pictures.ready.connect(lambda _path: self._paint(made))
        made.color, made.src = "#808080", ""
        return made

    def show(self, made, node, attributes):
        made.widget.setText(_text(node))
        made.widget.setChecked("pg-swatch-on" in node.get("c", ()))
        made.color, made.src = attributes.get("value", "") or "#808080", attributes.get("src", "")
        self._paint(made)

    def _paint(self, made):
        project = getattr(getattr(made.view, "context", None), "project", None)
        icon = made.pictures.icon(QFileInfo(str(Path(project) / made.src))) if project and made.src else None
        if icon is None:                        # картинки нет или ещё не готова — цвет слоя
            tile = QPixmap(self.SIZE)
            tile.fill(QColor(made.color))
            icon = QIcon(tile)
        made.widget.setIcon(icon)


class AddComponent(Kind):
    """«Добавить компонент» — то же окошко, что в старых «Свойствах»: поиск, группы, значки, ✓ у того, что уже есть
    (щелчок по нему показывает карточку), стрелки и Enter. Выбор уходит в C#: имя — добавить, «show:имя» — показать."""
    def make(self, name, tell, view):
        button = QPushButton()
        call(button.setText, tr("inspector.add_component"))
        made = Made(name, button)
        made.owned = []

        def open_popup():
            popup = AddComponentPopup(button, [component_name for component_name in schema.COMPONENTS if component_name != "Transform"], made.owned)
            popup.chosen.connect(lambda chosen: tell("set", value=chosen))
            popup.present.connect(lambda chosen: tell("set", value=f"show:{chosen}"))
            popup.move(button.mapToGlobal(button.rect().bottomLeft()))
            popup.show()
            made.popup = popup
        button.clicked.connect(lambda _=False: open_popup())
        return made

    def show(self, made, node, attributes):
        made.owned = [text for text in attributes.get("value", "").split(",") if text and not text.startswith("show:")]


class CardMenu(Kind):
    """«⋮» у карточки компонента: выпадающее меню (сбросить, выше, ниже, копировать, вставить, убрать, код) с чертами
    между группами, как в старых «Свойствах». Пункты приходят с элементом (options), выбор уходит номером пункта."""
    def make(self, name, tell, view):
        button = QPushButton("⋮")
        made = Made(name, button)
        made.items = []
        made.tell = tell
        button.clicked.connect(lambda _=False: self.build(made).exec(button.mapToGlobal(button.rect().bottomLeft())))
        return made

    @staticmethod
    def build(made):
        menu = QMenu(made.widget)
        for number, text in enumerate(made.items):
            if text == "-":
                menu.addSeparator()
            else:
                menu.addAction(text, lambda number=number: made.tell("set", value=str(number)))
        return menu

    def show(self, made, node, attributes):
        made.items = attributes.get("options", "").split("\n") if attributes.get("options") else []


class SearchSelect(Select):
    """Список с поиском: печатаешь — остаются подходящие строки; стрелка открывает окно с поиском."""
    def make(self, name, tell, view):
        box = SearchCombo()
        box.picked.connect(lambda row: tell("set", value=box.itemData(row)))
        return Made(name, box)


class Picture(Kind):
    """Картинка из проекта (элемент Image): вписана в 256 × 256, под прозрачными местами — шахматка, как в превью старых «Свойств».
    У элемента свой размер (style.width и style.height: шарик материала) — картинка ровно такая, а не 256.
    Файл поменяли на диске — картинка перечитывается (смотрим время правки)."""
    def make(self, name, tell, view):
        label = QLabel()
        label.setAlignment(Qt.AlignmentFlag.AlignCenter)
        made = Made(name, label)
        made.view = view
        made.seen = None
        return made

    def show(self, made, node, attributes):
        project = getattr(getattr(made.view, "context", None), "project", None)
        path = Path(project) / attributes.get("src", "") if project and attributes.get("src") else None
        wide, tall = (int(side) for side in node.get("s") or (SIDE, SIDE))
        stamp = (str(path), path.stat().st_mtime_ns, wide, tall) if path and path.is_file() else None
        if stamp == made.seen:
            return
        made.seen = stamp
        if node.get("s"):
            made.widget.setFixedSize(wide, tall)        # свой размер: место под картинку такое же, строка не растёт
        image = QPixmap(str(path)) if stamp else QPixmap()
        if image.isNull():
            made.widget.clear()
            return
        image = image.scaled(wide, tall, Qt.AspectRatioMode.KeepAspectRatio, Qt.TransformationMode.SmoothTransformation)
        shown = checkers(image.width(), image.height())
        painter = QPainter(shown)
        painter.drawPixmap(0, 0, image)
        painter.end()
        made.widget.setPixmap(shown)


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

    def show(self, made, node, attributes):
        made.key = attributes.get("title", "")
        self._paint(made)

    @staticmethod
    def _paint(made):
        project = getattr(getattr(made.view, "context", None), "project", None)
        if not project or not made.key:
            return
        icon = made.pictures.icon(QFileInfo(str(Path(project) / made.key)))
        if icon:
            made.widget.setPixmap(icon.pixmap(BALL))


REF_KINDS = {"file": Reference(), "entity": Reference(), "ball": Ball(), "ramp": Points(), "gradient": Points(), "anchors": Anchors(), "wave": Waves(), "swatch": Swatch(), "add_component": AddComponent(), "menu": CardMenu(), "search_select": SearchSelect(), "image": Picture()}
