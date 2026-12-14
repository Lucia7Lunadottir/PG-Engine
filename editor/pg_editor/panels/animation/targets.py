"""Слева в окне «Анимация»: что можно двигать. Кости, мимика, сам объект — и число для выбранного.

У кости: щелчок по ней — поворот (Turn), внутри — «Сдвиг» (Place). У клипа, переведённого из .anim, ещё группа
«Кости из .anim»: поза каждой кости по её пути — поворот, место, размер (BoneRotation, BonePosition, BoneScale)."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QLabel, QStackedWidget, QTreeWidget, QTreeWidgetItem, QVBoxLayout, QWidget

from ...core.anim import anim_clip as ac, anim_fields
from ...core import schema
from ...core.schema import Field
from ...kit import call, tr
from ...widgets.fields import EDITORS

TARGET = Qt.ItemDataRole.UserRole
SIMPLE = ("Turn", "Field", "Shape", "Event", *ac.OBJECT)      # у этих в названии строки — только цель


def row_title(track):
    """Подпись строки ключей: «Head», а у сдвига и поз из .anim — «Head · Сдвиг»."""
    target = track["target"] or track["kind"]
    if track["kind"] == "Event":
        return f"⚑ {target}"
    return target if track["kind"] in SIMPLE else f"{target.rsplit('/', 1)[-1]} · {tr('anim.kind_' + track['kind'])}"


class AnimTargets(QWidget):
    picked = pyqtSignal(object)         # (вид, цель) или None
    edited = pyqtSignal(object)         # новое значение выбранного

    def __init__(self):
        super().__init__()
        self.tree = QTreeWidget()
        self.value = QStackedWidget()
        self.note = QLabel()
        self.shape = None
        self.tree.setHeaderHidden(True)
        self.tree.currentItemChanged.connect(lambda item, _old: self.picked.emit(item.data(0, TARGET) if item else None))
        self.vector = EDITORS["vec3"](Field("value", "vec3", [0, 0, 0]))
        self.number = EDITORS["float"](Field("value", "float", 0, min=0, max=1))
        self.note.setWordWrap(True)
        self.note.setObjectName("hint")
        for widget in (self.note, self.vector, self.number):
            self.value.addWidget(widget)
        for editor in (self.vector, self.number):
            editor.edited.connect(self.edited)
        self.value.setMaximumHeight(64)
        self.field = None
        self.field_editor = None
        column = QVBoxLayout(self)
        column.setContentsMargins(6, 6, 6, 6)
        column.addWidget(self.tree, 1)
        column.addWidget(self.value)

    def fill(self, joints, shapes, fields=(), unity=(), children=()):
        """None — двигать нечего. unity — пути костей клипа из .anim. children — пути детей: их место, поворот, размер."""
        moving = [(k, "") for k in ac.OBJECT] + [(k, path) for path in children for k in ac.OBJECT]
        groups = () if joints is None else (("anim.object", moving), ("anim.fields", [("Field", f) for f in fields]), ("anim.bones", [("Turn", j) for j in joints]),
                                            ("anim.unity_bones", [("BoneRotation", p) for p in unity]), ("anim.face", [("Shape", s) for s in shapes]))
        shape = [(key, tuple(targets)) for key, targets in groups]
        if shape == self.shape:
            return
        self.shape = shape
        self.tree.clear()
        for key, targets in groups:
            if targets:
                top = QTreeWidgetItem(self.tree, [str(tr(key))])
                for kind, target in targets:
                    item = QTreeWidgetItem(top, [self._title(target) if kind == "Field" else target.rsplit("/", 1)[-1] if kind == "BoneRotation"
                                                 else f"{target} · {kind}" if kind in ac.OBJECT and target else target or kind])
                    item.setData(0, TARGET, (kind, target))
                    if kind == "BoneRotation":
                        item.setToolTip(0, target)
                    self._parts(item, kind, target)
                top.setExpanded(key in ("anim.object", "anim.fields", "anim.unity_bones"))

    @staticmethod
    def _parts(item, kind, target):
        """Внутри кости — другие её дорожки: у своей — «Сдвиг», у кости из .anim — «Место» и «Размер»."""
        for part in {"Turn": ("Place",), "BoneRotation": ("BonePosition", "BoneScale")}.get(kind, ()):
            QTreeWidgetItem(item, [str(tr(f"anim.kind_{part}"))]).setData(0, TARGET, (part, target))

    @staticmethod
    def _title(target):
        return " · ".join(schema.label(part) for part in target.split("."))

    def show_field(self, field, key):
        """Поле показываем тем же редактором, что и в «Свойствах»."""
        if field != self.field:
            if self.field_editor:
                self.value.removeWidget(self.field_editor)
                self.field_editor.deleteLater()
            self.field = field
            self.field_editor = EDITORS[field.kind](field)
            self.field_editor.edited.connect(lambda value, f=field: self.edited.emit(anim_fields.to_key(value, f)))
            self.value.addWidget(self.field_editor)
        self.field_editor.set_value(anim_fields.from_key(field, key))
        self.value.setCurrentWidget(self.field_editor)

    def explain(self, key):
        call(self.note.setText, tr(key))
        self.value.setCurrentWidget(self.note)

    def show_value(self, kind, value):
        editor = self.number if kind == "Shape" else self.vector
        editor.set_value(value)
        self.value.setCurrentWidget(editor)
