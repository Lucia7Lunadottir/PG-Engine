"""Графические API профиля сборки, как список Graphics APIs (её просьба 10.12: «несколько бекендов под лучший результат»).

«Автоматически» — в игру едут все API системы в рекомендуемом порядке. Выключено — список с галочками: какие API взять и
в каком порядке (стрелки). Игра пробует их по порядку: первый не завёлся у игрока — берёт следующий (GraphicsChoice.cs)."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QLabel, QListWidget, QListWidgetItem, QToolButton, QVBoxLayout, QWidget

from ...core import build_settings as settings
from ...kit import call, tr
from ...widgets.framed import framed


class GraphicsList(QWidget):
    changed = pyqtSignal(list, bool)            # порядок выбранных API, «автоматически»

    def __init__(self):
        super().__init__()
        self.target = settings.LINUX
        column = QVBoxLayout(self)
        row = QHBoxLayout()
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(6)
        self.auto = QCheckBox()
        self.apis = framed(QListWidget())
        self.hint = QLabel()
        call(self.auto.setText, tr("build.graphics_auto"))
        self.auto.toggled.connect(lambda _on: self._tell())
        self.apis.setMaximumHeight(96)
        self.apis.itemChanged.connect(lambda _item: self._tell())
        self.apis.currentRowChanged.connect(lambda _row: self._show_hint())
        self.hint.setObjectName("hint")
        self.hint.setWordWrap(True)
        arrows = QVBoxLayout()
        self.arrows = []
        for text, step in (("↑", -1), ("↓", 1)):
            button = QToolButton()
            button.setText(text)
            button.clicked.connect(lambda _=False, s=step: self._move(s))
            arrows.addWidget(button)
            self.arrows.append(button)
        arrows.addStretch(1)
        row.addWidget(self.apis, 1)
        row.addLayout(arrows)
        column.addWidget(self.auto)
        column.addLayout(row)
        column.addWidget(self.hint)

    def show_values(self, values):
        """Показать профиль: values["graphics"] — порядок выбранных, остальные API системы — ниже, без галочки."""
        self.target = values["target"]
        chosen = settings.graphics_order(values)
        rest = [api for api in settings.ALL_GRAPHICS if api not in chosen]
        self.apis.blockSignals(True)
        self.auto.blockSignals(True)
        self.auto.setChecked(values.get("auto_graphics", True))
        self.apis.clear()
        for api in [*chosen, *rest]:
            item = QListWidgetItem()
            call(item.setText, tr(f"build.graphics_{api}"))
            item.setData(Qt.ItemDataRole.UserRole, api)
            allowed = api in settings.GRAPHICS[self.target]
            item.setFlags(Qt.ItemFlag.ItemIsSelectable | Qt.ItemFlag.ItemIsUserCheckable | (Qt.ItemFlag.ItemIsEnabled if allowed else Qt.ItemFlag.NoItemFlags))
            item.setCheckState(Qt.CheckState.Checked if api in chosen else Qt.CheckState.Unchecked)
            if not allowed:
                call(item.setToolTip, tr(f"build.graphics_hint_{api}"))
            self.apis.addItem(item)
        self.apis.setCurrentRow(0)
        self.apis.blockSignals(False)
        self.auto.blockSignals(False)
        self.apis.setEnabled(not self.auto.isChecked())
        for button in self.arrows:
            button.setEnabled(not self.auto.isChecked())
        self._show_hint()

    def order(self):
        items = [self.apis.item(i) for i in range(self.apis.count())]
        return [i.data(Qt.ItemDataRole.UserRole) for i in items if i.checkState() == Qt.CheckState.Checked and i.flags() & Qt.ItemFlag.ItemIsEnabled]

    def _move(self, step):
        row = self.apis.currentRow()
        if row < 0 or not 0 <= row + step < self.apis.count():
            return
        item = self.apis.takeItem(row)
        self.apis.insertItem(row + step, item)
        self.apis.setCurrentRow(row + step)
        self._tell()

    def _tell(self):
        self.changed.emit(self.order(), self.auto.isChecked())

    def _show_hint(self):
        """Что за API выделен; первым в подсказке — порядок, которым игра будет их пробовать."""
        item = self.apis.currentItem()
        about = tr(f"build.graphics_hint_{item.data(Qt.ItemDataRole.UserRole)}") if item else ""
        call(self.hint.setText, f"{tr('build.graphics_order')} {' → '.join(self.order()) or 'Vulkan'}\n{about}")
