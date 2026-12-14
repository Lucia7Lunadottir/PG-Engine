"""Окно «Чем вызывать действие»: все устройства деревом, поиск и «Слушать» — нажать кнопку или сдвинуть стик на чём угодно
(её слова 10.12: меню Input «не поддерживает все типы устройств»)."""
from PyQt6.QtCore import Qt, QTimer, pyqtSignal
from PyQt6.QtWidgets import QDialog, QHeaderView, QLineEdit, QPushButton, QTreeWidget, QTreeWidgetItem, QVBoxLayout

from ...core.input import input_controls as controls
from ...kit import call, tr
from ...widgets.keys import button_name, key_name

PATH = Qt.ItemDataRole.UserRole
GATHER = 150            # мс: стик дал и «стик», и «ось X» — собрать всё сдвинутое и выбрать лучшее


def label(path):
    name = str(tr(f"control.{path.replace('/', '')}"))
    return name if not name.startswith("control.") else path.split("/")[-1]


class ControlPicker(QDialog):
    chosen = pyqtSignal(str)

    def __init__(self, parent, action_type=None, current=""):
        super().__init__(parent)
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        call(self.setWindowTitle, tr("input.pick_title"))
        self.resize(620, 640)
        self.action_type = action_type
        self.heard = []
        self.search = QLineEdit()
        self.tree = QTreeWidget()
        self.listen = QPushButton(checkable=True)
        call(self.search.setPlaceholderText, tr("input.pick_search"))
        self.search.setClearButtonEnabled(True)
        self.search.textChanged.connect(self._filter)
        call(self.listen.setText, tr("input.pick_listen"))
        self.listen.toggled.connect(self._listening)
        self.tree.setHeaderHidden(True)
        self.tree.setColumnCount(2)
        self.tree.header().setStretchLastSection(False)
        self.tree.header().setSectionResizeMode(0, QHeaderView.ResizeMode.ResizeToContents)     # название целиком, путь — справа
        self.tree.header().setSectionResizeMode(1, QHeaderView.ResizeMode.Stretch)
        self.tree.itemActivated.connect(lambda item, _c: item.data(0, PATH) and self._pick(item.data(0, PATH)))
        self.wait = QTimer(self, singleShot=True, interval=GATHER, timeout=self._decide)
        self._fill(current)
        column = QVBoxLayout(self)
        for widget in (self.listen, self.search, self.tree):
            column.addWidget(widget)
        self.search.setFocus()

    def _fill(self, current):
        fits = controls.FITS.get(self.action_type, ())
        for device in controls.devices():
            top = QTreeWidgetItem(self.tree, [str(tr(f"input.device_{device['name']}"))])
            for group in device["groups"]:
                kind = f"{tr('input.group_' + group['name'])} · {tr('input.kind_' + group['kind'])}"
                branch = QTreeWidgetItem(top, [kind])
                branch.setDisabled(bool(fits) and group["kind"] not in fits)          # стик для кнопки не подходит
                for path in group["controls"]:
                    item = QTreeWidgetItem(branch, [label(path), path])
                    item.setData(0, PATH, path)
                    if path == current:
                        self.tree.setCurrentItem(item)
        self.tree.collapseAll()
        if self.tree.currentItem():
            self.tree.scrollToItem(self.tree.currentItem())

    def _filter(self, text):
        wanted = text.strip().lower()
        for d in range(self.tree.topLevelItemCount()):
            device = self.tree.topLevelItem(d)
            shown_device = False
            for g in range(device.childCount()):
                group = device.child(g)
                shown_group = False
                for c in range(group.childCount()):
                    item = group.child(c)
                    hit = not wanted or wanted in item.text(0).lower() or wanted in item.text(1).lower()
                    item.setHidden(not hit)
                    shown_group |= hit
                group.setHidden(not shown_group)
                group.setExpanded(bool(wanted) and shown_group)
                shown_device |= shown_group
            device.setHidden(not shown_device)
            device.setExpanded(bool(wanted) and shown_device)

    # --- слушать -------------------------------------------------------------------------
    def _listening(self, on):
        call(self.listen.setText, tr("input.pick_listening" if on else "input.pick_listen"))
        self.heard = []
        if on:
            self.setFocus()

    def hear(self, control):
        """Нажали или сдвинули что-то на геймпаде или джойстике (приходит из вкладки)."""
        if self.listen.isChecked():
            self.heard.append(control)
            self.wait.start()

    def keyPressEvent(self, e):
        if self.listen.isChecked() and e.key() == Qt.Key.Key_Escape:
            return self.listen.setChecked(False)        # передумали; сам Escape выбирают в списке (так у неё 10.12 WASD стали ждать Escape)
        if self.listen.isChecked() and (name := key_name(e)):
            return self._pick(name)
        super().keyPressEvent(e)

    def mousePressEvent(self, e):
        if self.listen.isChecked() and not self.listen.underMouse() and (name := button_name(e)):
            return self._pick(name)
        super().mousePressEvent(e)

    def _decide(self):
        if (path := controls.best(self.heard, self.action_type)) is not None:
            self._pick(path)
        self.heard = []

    def _pick(self, path):
        self.chosen.emit(path)
        self.accept()
