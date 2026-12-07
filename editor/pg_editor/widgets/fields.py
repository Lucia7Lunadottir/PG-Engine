"""Редакторы значений для инспектора. Новый вид поля = новый класс + запись в EDITORS.

У каждого редактора одинаковый интерфейс: set_value(value) и сигнал edited(value).
"""
from pathlib import Path

from PyQt6.QtCore import QEvent, Qt, pyqtSignal
from PyQt6.QtGui import QColor
from PyQt6.QtWidgets import (QCheckBox, QColorDialog, QComboBox, QFileDialog, QHBoxLayout, QLabel,
                             QLineEdit, QPushButton, QToolButton, QWidget)

from ..core import clips
from .shapes_field import ShapesEditor
from .number_box import DragLabel, FloatBox, IntBox


class _Combo(QComboBox):
    """Прокрутка панели колесом не должна случайно менять выбор."""

    def wheelEvent(self, event):
        event.ignore()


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

    def label(self):
        """Подпись поля слева."""
        return QLabel(self.field.name)


class FloatEditor(FieldEditor):
    box_type = FloatBox

    def build(self):
        self.box = self.box_type(self.field.min, self.field.max)
        self.box.valueChanged.connect(self.edited.emit)
        self.row.addWidget(self.box, 1)

    def label(self):
        return DragLabel(self.field.name, self.box)

    def set_value(self, value):
        self.box.blockSignals(True)
        self.box.setValue(value)
        self.box.blockSignals(False)


class IntEditor(FloatEditor):
    box_type = IntBox


class Vec3Editor(FieldEditor):
    def build(self):
        self.value, self.boxes = [0, 0, 0], []
        for i, axis in enumerate("XYZ"):
            box = FloatBox(self.field.min, self.field.max)
            box.setProperty("axis", axis)
            box.valueChanged.connect(lambda v, n=i: self._edit(n, v))
            label = DragLabel(axis, box)
            label.setObjectName("axis")
            self.row.addWidget(label)
            self.row.addWidget(box, 1)
            self.boxes.append(box)

    def _edit(self, index, number):
        # остальные оси берём из данных: поле показывает их округлёнными
        self.value[index] = number
        self.edited.emit(list(self.value))

    def set_value(self, value):
        self.value = list(value)
        for box, number in zip(self.boxes, value):
            box.blockSignals(True)
            box.setValue(number)
            box.blockSignals(False)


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
        self.box = QLineEdit()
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
        self.button = QPushButton()
        self.button.clicked.connect(self._pick)
        self.row.addWidget(self.button)
        self.value = "#ffffff"

    def _pick(self):
        color = QColorDialog.getColor(QColor(self.value), self.window())
        if color.isValid():
            self.edited.emit(color.name())

    def set_value(self, value):
        self.value = value
        dark = QColor(value).lightnessF() < .55
        self.button.setText(value)
        self.button.setStyleSheet(f"background: {QColor(value).name()}; color: {'white' if dark else 'black'};")


class FileEditor(FieldEditor):
    """Файл проекта: выбрать в окне или перетащить сюда мышью. options — расширения."""

    def build(self):
        self.context, self.value = None, ""
        self.button, clear = QPushButton(), QToolButton()
        self.button.setAcceptDrops(True)
        self.button.installEventFilter(self)
        self.button.clicked.connect(self._pick)
        clear.setText("✕")
        clear.clicked.connect(lambda: self.value and self.edited.emit(""))
        self.row.addWidget(self.button, 1)
        self.row.addWidget(clear)

    def attach(self, context):
        self.context = context

    def set_value(self, value):
        self.value = value
        self.button.setText(Path(value).name if value else "…")
        self.button.setToolTip(value)

    def _use(self, path):
        """Запомнить файл, если он подходит и лежит в проекте."""
        project = self.context and self.context.project
        path = Path(path).resolve()
        if project and path.suffix[1:].lower() in self.field.options and path.is_relative_to(Path(project).resolve()):
            self.edited.emit(path.relative_to(Path(project).resolve()).as_posix())
            return True
        return False

    def _pick(self):
        if self.context and self.context.project:
            kinds = " ".join(f"*.{e}" for e in self.field.options)
            path, _ = QFileDialog.getOpenFileName(self.window(), self.field.name, str(self.context.project), f"{kinds} ({kinds})")
            if path:
                self._use(path)

    def eventFilter(self, watched, event):
        if event.type() == QEvent.Type.DragEnter and event.mimeData().hasUrls():
            event.acceptProposedAction()
            return True
        if event.type() == QEvent.Type.Drop:
            any(self._use(url.toLocalFile()) for url in event.mimeData().urls())
            event.setDropAction(Qt.DropAction.CopyAction)
            event.accept()
            return True
        return super().eventFilter(watched, event)


class EntityEditor(FieldEditor):
    """Другой объект сцены."""

    def build(self):
        self.context, self.value = None, ""
        self.box = _Combo()
        self.box.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.box.activated.connect(lambda i: self.edited.emit(self.box.itemData(i)))
        self.row.addWidget(self.box)

    def attach(self, context):
        self.context = context

    def set_value(self, value):
        self.value = value
        self.box.clear()
        self.box.addItem("—", "")
        for item_id, entity in self.context.doc.ordered("scene") if self.context else ():
            if not entity["folder"]:
                self.box.addItem(entity["name"], item_id)
        self.box.setCurrentIndex(max(0, self.box.findData(value)))


class ClipEditor(FieldEditor):
    """Анимация: выбрать из списка или перетащить файл."""

    def build(self):
        self.context, self.value = None, ""
        self.box = _Combo()
        self.box.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.box.setMinimumContentsLength(8)
        self.box.setSizeAdjustPolicy(QComboBox.SizeAdjustPolicy.AdjustToMinimumContentsLengthWithIcon)
        self.box.setAcceptDrops(True)
        self.box.installEventFilter(self)
        self.box.activated.connect(lambda i: self.edited.emit(self.box.itemData(i)))
        self.row.addWidget(self.box)

    def attach(self, context):
        self.context = context

    def set_value(self, value):
        self.value = value
        self._fill()

    def _fill(self):
        project = self.context and self.context.project
        found = clips.in_project(project) if project else []
        if self.value and self.value not in found:
            found.insert(0, self.value)         # файл пропал, но выбор не теряем
        self.box.clear()
        self.box.addItem("—", "")
        for clip in found:
            self.box.addItem(clips.title(clip), clip)
        self.box.setCurrentIndex(max(0, self.box.findData(self.value)))
        self.box.setToolTip(self.value)

    def _use(self, path):
        project, path = self.context and self.context.project, Path(path)
        if project and path.is_relative_to(project) and (found := clips.in_file(Path(project), path)):
            self.edited.emit(found[0])

    def eventFilter(self, watched, event):
        if event.type() == QEvent.Type.MouseButtonPress:
            self._fill()                        # вдруг добавили новые файлы
        if event.type() == QEvent.Type.DragEnter and event.mimeData().hasUrls():
            event.acceptProposedAction()
            return True
        if event.type() == QEvent.Type.Drop:
            self._use(event.mimeData().urls()[0].toLocalFile())
            event.setDropAction(Qt.DropAction.CopyAction)
            event.accept()
            return True
        return super().eventFilter(watched, event)


EDITORS = {"float": FloatEditor, "int": IntEditor, "vec3": Vec3Editor, "bool": BoolEditor,
           "str": StrEditor, "enum": EnumEditor, "color": ColorEditor, "file": FileEditor, "clip": ClipEditor, "shapes": ShapesEditor, "entity": EntityEditor}
