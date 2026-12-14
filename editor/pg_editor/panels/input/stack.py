"""Части правой колонки «Управления», как в окне Input Actions: раскрывающийся раздел со «＋» справа и список пунктов
(Interactions, Processors) — у каждого стрелки порядка, ✕ и свои параметры. Сами ничего не хранят: показывают и говорят, что сделали."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QFormLayout, QFrame, QHBoxLayout, QLabel, QMenu, QSizePolicy, QToolButton, QVBoxLayout, QWidget

from ...core.input import input_bindings as kinds
from ...kit import call, tr
from ...widgets.number_box import FloatBox, IntBox
from ...widgets.safe_combo import SafeCombo

LABEL_WIDTH = 135           # подписи одной колонкой: ровно, как в свойствах Input Actions
HEADER = "QToolButton { border: none; background: transparent; font-weight: 600; padding: 2px 0; text-align: left; }"


def form():
    rows = QFormLayout()
    rows.setLabelAlignment(Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignVCenter)
    rows.setFieldGrowthPolicy(QFormLayout.FieldGrowthPolicy.AllNonFixedFieldsGrow)
    rows.setHorizontalSpacing(12)
    rows.setVerticalSpacing(8)
    return rows


def caption(key):
    label = QLabel()
    label.setFixedWidth(LABEL_WIDTH)
    label.setWordWrap(True)                 # длинная подпись — в две строки, а не обрезана
    call(label.setText, tr(key))
    return label


def narrow(box):
    """Выпадающий список не распирает колонку длинным пунктом: ширина — по колонке, а не по самому длинному тексту."""
    box.setSizeAdjustPolicy(box.SizeAdjustPolicy.AdjustToMinimumContentsLengthWithIcon)
    box.setMinimumContentsLength(8)
    return box


def editor(key, value, done):
    """Поле одного параметра: да/нет, выбор из списка, целое или дробное число. done(новое значение)."""
    if isinstance(value, bool):
        box = QCheckBox()
        box.setChecked(value)
        box.toggled.connect(done)
        return box
    if key in kinds.CHOICES:
        box = narrow(SafeCombo())
        for choice in kinds.CHOICES[key]:
            call(box.addItem, tr(f"input.choice_{choice}"), choice)
        box.setCurrentIndex(max(0, box.findData(value)))
        box.activated.connect(lambda _i: done(box.currentData()))
        return box
    box = IntBox(0, 100) if isinstance(value, int) else FloatBox(-10000, 10000)       # колесо их меняет только после щелчка
    box.setKeyboardTracking(False)
    box.setValue(value)
    box.valueChanged.connect(lambda v: done(int(v) if isinstance(value, int) else round(float(v), 4)))
    if not isinstance(value, int) and key in ("duration", "tapTime", "tapDelay", "pressPoint", "min", "max") and not value:
        call(box.setToolTip, tr("input.value_default"))         # 0 — из «Настроек проекта»
    return box


class Section(QWidget):
    """Заголовок «▾ Название» (щелчок сворачивает) и, если нужно, «＋» справа; под ним — содержимое."""
    plus = pyqtSignal()

    def __init__(self, title, with_plus=False):
        super().__init__()
        column = QVBoxLayout(self)
        head = QHBoxLayout()
        column.setContentsMargins(0, 4, 0, 4)
        column.setSpacing(6)
        self.fold = QToolButton()
        self.add = QToolButton()
        self.fold.setStyleSheet(HEADER)    # заголовок раздела — плоский, слева, во всю ширину (её 10.12: «кривое»)
        self.fold.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Fixed)
        self.fold.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextBesideIcon)
        self.fold.setArrowType(Qt.ArrowType.DownArrow)
        self.fold.setAutoRaise(True)
        call(self.fold.setText, tr(title))
        self.fold.clicked.connect(self._toggle)
        self.add.setText("＋")
        self.add.setAutoRaise(True)
        self.add.setVisible(with_plus)
        self.add.clicked.connect(lambda _=False: self.plus.emit())
        head.addWidget(self.fold, 1)
        head.addWidget(self.add)
        column.addLayout(head)
        self.body = QWidget()
        self.inside = QVBoxLayout(self.body)
        self.inside.setContentsMargins(14, 0, 0, 0)
        self.inside.setSpacing(6)
        column.addWidget(self.body)
        line = QFrame()
        line.setFrameShape(QFrame.Shape.HLine)
        line.setObjectName("hint")
        column.addWidget(line)

    def _toggle(self):
        self.body.setVisible(not self.body.isVisible())
        self.fold.setArrowType(Qt.ArrowType.DownArrow if self.body.isVisible() else Qt.ArrowType.RightArrow)


class StackList(Section):
    """Interactions или Processors: пункты по порядку."""
    added = pyqtSignal(str)
    removed = pyqtSignal(int)
    moved = pyqtSignal(int, int)            # номер, шаг (−1 вверх, +1 вниз)
    changed = pyqtSignal(int, str, object)  # номер, параметр, значение

    def __init__(self, title, prefix):
        super().__init__(title, with_plus=True)
        self.prefix = prefix
        self.choices = ()
        self.plus.connect(self._menu)
        self.empty = QLabel()
        self.empty.setObjectName("hint")
        call(self.empty.setText, tr(f"{prefix}none"))
        self.items = QVBoxLayout()
        self.items.setSpacing(6)
        self.inside.addLayout(self.items)
        self.inside.addWidget(self.empty)

    def show_items(self, items, choices):
        """items — [{"name", параметры}]; choices — что можно добавить «＋» (только подходящие значению действия)."""
        self.choices = choices
        while self.items.count():
            widget = self.items.takeAt(0).widget()
            widget.hide()
            widget.deleteLater()
        for index, item in enumerate(items):
            self.items.addWidget(self._card(index, item, len(items)))
        self.empty.setVisible(not items)

    def _card(self, index, item, count):
        card = QFrame()
        column = QVBoxLayout()
        head = QHBoxLayout()
        card.setObjectName("bindingRow")
        card.setLayout(column)
        title = QLabel()
        call(title.setText, tr(f"{self.prefix}{item['name']}"))
        head.addWidget(title, 1)
        for text, step, can in (("↑", -1, index > 0), ("↓", 1, index < count - 1)):
            button = QToolButton()
            button.setText(text)
            button.setAutoRaise(True)
            button.setEnabled(can)
            button.clicked.connect(lambda _=False, s=step: self.moved.emit(index, s))
            head.addWidget(button)
        remove = QToolButton()
        remove.setText("✕")
        remove.setAutoRaise(True)
        remove.clicked.connect(lambda _=False: self.removed.emit(index))
        head.addWidget(remove)
        column.addLayout(head)
        rows = form()
        for key, value in item.items():
            if key != "name":
                rows.addRow(caption(f"input.value_{key}"), editor(key, value, lambda v, k=key: self.changed.emit(index, k, v)))
        column.addLayout(rows)
        return card

    def _menu(self):
        menu = QMenu(self)
        for name in self.choices:
            menu.addAction(str(tr(f"{self.prefix}{name}")), lambda n=name: self.added.emit(n))
        menu.exec(self.add.mapToGlobal(self.add.rect().bottomLeft()))
