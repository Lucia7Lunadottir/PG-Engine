"""Редакторы значений для инспектора. Новый вид поля = новый класс + запись в EDITORS.

У каждого редактора одинаковый интерфейс: set_value(value) и сигнал edited(value).
"""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QLabel, QLineEdit, QWidget

from ..core import kelvin, schema, several
from .bone_fields import BoneEditor, BonesEditor
from .color import ColorButton
from .event_field import EventEditor
from .shapes_field import ShapesEditor
from .material_slots import MaterialSlots
from .ramp_fields import GradientEditor, RampEditor
from .sound_fields import GroupEditor, SoundEditor
from .text_box import TextBox
from .text_key_field import TextKeyEditor
from .reference_fields import ClipEditor, EntityEditor, FileEditor
from .number_box import DragLabel, FloatBox, IntBox
from .safe_combo import SafeCombo
from .safe_slider import SafeSlider

SLIDER_STEPS = 1000


_Combo = SafeCombo         # прокрутка панели колесом не должна случайно менять выбор


class FieldEditor(QWidget):
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.row = QHBoxLayout(self)
        self.row.setContentsMargins(0, 0, 0, 0)
        self.row.setSpacing(6)
        self.build()

    def build(self):
        raise NotImplementedError

    def attach(self, context):
        """Редактор поставили в «Свойства»: context знает документ (doc) и папку проекта (project)."""

    def set_value(self, value):
        raise NotImplementedError

    def show_mixed(self, values):
        """Выделено несколько, и у них разное: values — значение каждого. Числа и векторы показывают «—» (FloatEditor, Vec3Editor)."""

    def label(self):
        """Подпись поля слева."""
        return QLabel(schema.label(self.field.name))


class FloatEditor(FieldEditor):
    box_type = FloatBox

    def build(self):
        self.box = self.box_type(self.field.min, self.field.max)
        self.box.valueChanged.connect(self._changed)
        self.box.forced.connect(self._changed)
        self.slider = SafeSlider(Qt.Orientation.Horizontal) if self.field.slider or (self.field.min, self.field.max) == (0, 1) else None
        if self.slider:
            self.slider.setRange(0, SLIDER_STEPS)
            self.slider.valueChanged.connect(lambda v: self.box.setValue(self.box.kind(self.field.min + (self.field.max - self.field.min) * v / SLIDER_STEPS)))
            self.row.addWidget(self.slider, 2)
        self.swatch = self._ramp()
        self.row.addWidget(self.box, 1)

    def _ramp(self):
        """Температура света: под ползунком — какого цвета свет при каждом значении, рядом — цвет сейчас (её просьба 10.12)."""
        if self.field.ramp != "kelvin" or not self.slider:
            return None
        self.slider.setStyleSheet(
            f"QSlider::groove:horizontal {{ height: 10px; border-radius: 5px; background: {kelvin.gradient(self.field.min, self.field.max)}; }}"
            "QSlider::handle:horizontal { width: 12px; margin: -4px 0; border-radius: 6px; background: #f4f4f4; border: 1px solid #333; }")
        swatch = QLabel()
        swatch.setFixedSize(22, 18)
        self.row.addWidget(swatch)
        return swatch

    def _show_swatch(self, value):
        if self.swatch is not None:
            self.swatch.setStyleSheet(f"background: {kelvin.hex_color(value)}; border: 1px solid #333; border-radius: 4px;")
            self.swatch.setToolTip(f"{round(value)} K")

    def _changed(self, value):
        self._place_slider(value)
        self.edited.emit(value)

    def _place_slider(self, value):
        self._show_swatch(value)
        if self.slider:
            self.slider.blockSignals(True)
            self.slider.setValue(round((value - self.field.min) / ((self.field.max - self.field.min) or 1) * SLIDER_STEPS))
            self.slider.blockSignals(False)

    def label(self):
        return DragLabel(schema.label(self.field.name), self.box)

    def set_value(self, value):
        self.box.blockSignals(True)
        self.box.setValue(value)
        self.box.blockSignals(False)
        self.box.mixed = False
        self._place_slider(value)

    def show_mixed(self, values):
        if any(v != values[-1] for v in values):
            self.box.show_mixed()


class IntEditor(FloatEditor):
    box_type = IntBox


class Vec3Editor(FieldEditor):
    axes = "XYZ"

    def build(self):
        self.value, self.boxes = [0] * len(self.axes), []
        for i, axis in enumerate(self.axes):
            box = FloatBox(self.field.min, self.field.max)
            box.setDecimals(3)
            box.setMinimumWidth(38)
            box.setProperty("axis", axis)
            box.valueChanged.connect(lambda v, n=i: self._edit(n, v))
            box.forced.connect(lambda v, n=i: self._edit(n, v, forced=True))
            label = DragLabel(axis, box)
            label.setObjectName("axis")
            self.row.addWidget(label)
            self.row.addWidget(box, 1)
            self.boxes.append(box)

    def _edit(self, index, number, forced=False):
        # остальные оси берём из данных: поле показывает их округлёнными
        self.value[index] = number
        self.edited.emit(several.Forced(self.value, index) if forced else list(self.value))

    def set_value(self, value):
        self.value = list(value)
        for box, number in zip(self.boxes, value):
            box.blockSignals(True)
            box.setValue(number)
            box.blockSignals(False)
            box.mixed = False

    def show_mixed(self, values):
        for axis, box in enumerate(self.boxes):         # «—» только у той оси, что разная
            if any(len(v) > axis and v[axis] != values[-1][axis] for v in values if isinstance(v, list)):
                box.show_mixed()


class Vec2Editor(Vec3Editor):
    axes = "XY"


class BoolEditor(FieldEditor):
    def build(self):
        self.box = QCheckBox()
        self.box.clicked.connect(self.edited.emit)
        self.row.addWidget(self.box)
        self.row.addStretch()

    def set_value(self, value):
        self.box.setChecked(value)


class StrEditor(FieldEditor):
    def build(self):
        self.box = TextBox() if self.field.lines else QLineEdit()        # lines — текст, а не имя: можно в несколько строк
        self.box.editingFinished.connect(self._finish)
        self.row.addWidget(self.box)
        self.old = ""

    def _finish(self):
        if self.box.text() != self.old:
            self.old = self.box.text()
            self.edited.emit(self.old)

    def set_value(self, value):
        if value != self.old or not self.box.hasFocus():
            self.old = value
            self.box.setText(value)


class EnumEditor(FieldEditor):
    def build(self):
        self.box = _Combo()
        self.box.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.box.addItems(self.field.options)
        self.box.textActivated.connect(self.edited.emit)
        self.row.addWidget(self.box)

    def set_value(self, value):
        self.box.setCurrentIndex(self.box.findText(value))


class ColorEditor(FieldEditor):
    def build(self):
        self.button = ColorButton()
        self.button.edited.connect(lambda color: self.edited.emit(color))
        self.row.addWidget(self.button)

    def set_value(self, value):
        self.button.show_color(value)


from .list_field import ListEditor
from .choice_field import ChoiceEditor

EDITORS = {"float": FloatEditor, "int": IntEditor, "vec3": Vec3Editor, "vec2": Vec2Editor, "bool": BoolEditor,
           "str": StrEditor, "enum": EnumEditor, "color": ColorEditor, "file": FileEditor, "clip": ClipEditor, "shapes": ShapesEditor, "bone": BoneEditor, "bones": BonesEditor, "entity": EntityEditor, "event": EventEditor, "sound": SoundEditor, "audio_group": GroupEditor, "text_key": TextKeyEditor, "materials": MaterialSlots, "ramp": RampEditor, "gradient": GradientEditor, "list": ListEditor, "choice": ChoiceEditor}
