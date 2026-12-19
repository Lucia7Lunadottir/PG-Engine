"""Редакторы значений для «Свойств»: число, галочка, вектор, цвет, список… Новый вид поля = новый класс + запись в EDITORS.

У каждого редактора одинаковый интерфейс (как PropertyField в UI Toolkit):
    set_value(value)   — показать значение из документа (сигнал при этом НЕ отправляется);
    edited(value)      — сигнал: человек поменял значение; «Свойства» запишут его через doc.patch.

Как поле попадает в «Свойства»: struct движка с [AddComponentMenu] → data/generated/components.json (пишет сборка) → schema.Field → EDITORS[field.kind](field) → строка формы.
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
from .name_fields import InputActionEditor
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
    """
    Общий предок всех полей. Сам ничего не показывает: собирает строку (QHBoxLayout) и зовёт build()
    наследника — так в C# делают abstract-метод. Наследник кладёт свои виджеты в self.row.
    """
    edited = pyqtSignal(object)         # новое значение; object — любой тип: число, список, строка

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.row = QHBoxLayout(self)
        self.row.setContentsMargins(0, 0, 0, 0)
        self.row.setSpacing(6)
        self.build()

    def build(self):
        """Создать виджеты поля и положить в self.row. Обязателен у наследника (abstract)."""
        raise NotImplementedError

    def attach(self, context):
        """Редактор поставили в «Свойства»: context знает документ (doc) и папку проекта (project)."""

    def set_value(self, value):
        """Показать значение, не отправляя edited. Обязателен у наследника."""
        raise NotImplementedError

    def show_mixed(self, values):
        """Выделено несколько, и у них разное: values — значение каждого. Числа и векторы показывают «—» (FloatEditor, Vec3Editor)."""

    def label(self):
        """Подпись поля слева."""
        return QLabel(schema.label(self.field.name))


class FloatEditor(FieldEditor):
    """Число: окошко (тянуть подпись мышью — как в Unity) и, если задано slider или диапазон 0…1, ползунок."""
    box_type = FloatBox                 # IntEditor подменяет на IntBox — остальное общее

    def build(self):
        self.box = self.box_type(self.field.min, self.field.max)
        self.box.valueChanged.connect(self._changed)
        self.box.forced.connect(self._changed)
        self.slider = None
        if self.field.slider or (self.field.min, self.field.max) == (0, 1):
            self.slider = SafeSlider(Qt.Orientation.Horizontal)
            self.slider.setRange(0, SLIDER_STEPS)
            self.slider.valueChanged.connect(self._slider_moved)
            self.row.addWidget(self.slider, 2)
        self.swatch = self._ramp()
        self.row.addWidget(self.box, 1)

    def _slider_moved(self, step):
        """Ползунок целый, от 0 до SLIDER_STEPS: перевести шаг в число поля и показать в окошке."""
        share = step / SLIDER_STEPS
        number = self.field.min + (self.field.max - self.field.min) * share
        self.box.setValue(self.box.kind(number))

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
        """Квадратик цвета света рядом с температурой (только у поля с ramp «kelvin»)."""
        if self.swatch is not None:
            self.swatch.setStyleSheet(f"background: {kelvin.hex_color(value)}; border: 1px solid #333; border-radius: 4px;")
            self.swatch.setToolTip(f"{round(value)} K")

    def _changed(self, value):
        """Число поменяли в окошке или ползунком: подвинуть ползунок и сказать «Свойствам»."""
        self._place_slider(value)
        self.edited.emit(value)

    def _place_slider(self, value):
        """Поставить ползунок под число. blockSignals — чтобы ползунок не прислал это же число обратно."""
        self._show_swatch(value)
        if self.slider:
            width = (self.field.max - self.field.min) or 1
            self.slider.blockSignals(True)
            self.slider.setValue(round((value - self.field.min) / width * SLIDER_STEPS))
            self.slider.blockSignals(False)

    def label(self):
        """Подпись, которую можно тянуть мышью влево-вправо — число меняется (как в Unity)."""
        return DragLabel(schema.label(self.field.name), self.box)

    def set_value(self, value):
        self.box.blockSignals(True)
        self.box.setValue(value)
        self.box.blockSignals(False)
        self.box.mixed = False
        self._place_slider(value)

    def show_mixed(self, values):
        """У выделенных объектов числа разные — показать «—»."""
        if any(value != values[-1] for value in values):
            self.box.show_mixed()


class IntEditor(FloatEditor):
    """Целое число: то же, что FloatEditor, только окошко без дробей."""
    box_type = IntBox


class Vec3Editor(FieldEditor):
    """Вектор X Y Z: три окошка с цветными подписями осей, каждую подпись можно тянуть мышью."""
    axes = "XYZ"

    def build(self):
        self.value = [0] * len(self.axes)          # всё значение: при правке одной оси отправляется целиком
        self.boxes = []
        for index, axis in enumerate(self.axes):
            box = FloatBox(self.field.min, self.field.max)
            box.setDecimals(3)
            box.setMinimumWidth(38)
            box.setProperty("axis", axis)
            box.valueChanged.connect(lambda number, index=index: self._edit(index, number))
            box.forced.connect(lambda number, index=index: self._edit(index, number, forced=True))
            label = DragLabel(axis, box)
            label.setObjectName("axis")
            self.row.addWidget(label)
            self.row.addWidget(box, 1)
            self.boxes.append(box)

    def _edit(self, index, number, forced=False):
        """Поменяли одну ось. Остальные оси берём из данных, а не из окошек: окошки показывают их округлёнными.
        forced — ввели число руками при нескольких выделенных: только эта ось у всех (several.Forced)."""
        self.value[index] = number
        self.edited.emit(several.Forced(self.value, index) if forced else list(self.value))

    def set_value(self, value):
        """Показать вектор: по числу в каждое окошко, без сигналов."""
        self.value = list(value)
        for box, number in zip(self.boxes, value):
            box.blockSignals(True)
            box.setValue(number)
            box.blockSignals(False)
            box.mixed = False

    def show_mixed(self, values):
        """«—» только у той оси, что у выделенных разная."""
        for axis, box in enumerate(self.boxes):         # «—» только у той оси, что разная
            if any(len(value) > axis and value[axis] != values[-1][axis] for value in values if isinstance(value, list)):
                box.show_mixed()


class Vec2Editor(Vec3Editor):
    """Вектор X Y: то же, что Vec3Editor, с двумя осями."""
    axes = "XY"


class BoolEditor(FieldEditor):
    """Галочка."""

    def build(self):
        self.box = QCheckBox()
        self.box.clicked.connect(self.edited.emit)
        self.row.addWidget(self.box)
        self.row.addStretch()

    def set_value(self, value):
        """Поставить или снять галочку (setChecked сигнал clicked не шлёт — только нажатие мышью)."""
        self.box.setChecked(value)


class StrEditor(FieldEditor):
    """Текст. Значение уходит, когда закончили ввод (Enter или ушли из поля), а не на каждую букву."""

    def build(self):
        self.box = TextBox() if self.field.lines else QLineEdit()        # lines — текст, а не имя: можно в несколько строк
        self.box.editingFinished.connect(self._finish)
        self.row.addWidget(self.box)
        self.old = ""

    def _finish(self):
        """Ввод закончен: отправить, если текст правда другой (иначе вышла бы пустая правка в Ctrl+Z)."""
        if self.box.text() != self.old:
            self.old = self.box.text()
            self.edited.emit(self.old)

    def set_value(self, value):
        """Показать текст. Пока человек печатает в этом поле, тот же текст не перезаписываем: прыгнул бы курсор."""
        if value != self.old or not self.box.hasFocus():
            self.old = value
            self.box.setText(value)


class EnumEditor(FieldEditor):
    """Выпадающий список вариантов (options в JSON). Колесо мыши над ним не меняет выбор, пока не щёлкнули."""

    def build(self):
        self.box = _Combo()
        self.box.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.box.addItems(self.field.options)
        self.box.textActivated.connect(self.edited.emit)
        self.row.addWidget(self.box)

    def set_value(self, value):
        """Выбрать вариант по тексту."""
        self.box.setCurrentIndex(self.box.findText(value))


class ColorEditor(FieldEditor):
    """Цвет: кнопка-образец, по щелчку — окно выбора цвета (widgets/color.py)."""

    def build(self):
        self.button = ColorButton()
        self.button.edited.connect(self.edited.emit)
        self.row.addWidget(self.button)

    def set_value(self, value):
        """Покрасить кнопку в цвет «#rrggbb»."""
        self.button.show_color(value)


from .list_field import ListEditor
from .choice_field import ChoiceEditor

# kind поля в JSON → класс редактора. Новый вид поля: класс выше (или в своём файле) + строка здесь.
EDITORS = {
    "float": FloatEditor,
    "int": IntEditor,
    "vec3": Vec3Editor,
    "vec2": Vec2Editor,
    "bool": BoolEditor,
    "str": StrEditor,
    "enum": EnumEditor,
    "color": ColorEditor,
    "file": FileEditor,             # файл проекта: картинка, модель, материал (reference_fields.py)
    "clip": ClipEditor,             # клип анимации модели
    "shapes": ShapesEditor,         # мимика (blend shapes)
    "bone": BoneEditor,
    "bones": BonesEditor,
    "entity": EntityEditor,         # ссылка на объект сцены
    "event": EventEditor,           # событие, как UnityEvent
    "sound": SoundEditor,
    "audio_group": GroupEditor,     # группа микшера
    "input_action": InputActionEditor,      # действие вкладки «Управление»
    "text_key": TextKeyEditor,      # ключ таблицы языков
    "materials": MaterialSlots,     # слоты материалов Mesh Renderer
    "ramp": RampEditor,             # кривая
    "gradient": GradientEditor,
    "list": ListEditor,             # список строк со своими полями
    "choice": ChoiceEditor,         # выбор из списка, который считается на лету (core/logic/choices.py)
    "sprite_slice": StrEditor,      # имя спрайта из «Редактора спрайтов»: список имён — в «Свойствах» на C# (FieldMakers.ChoiceMaker)
}
