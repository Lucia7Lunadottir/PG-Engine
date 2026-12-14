"""«Иерархия»: дерево объектов сцены с папками, поиском и веткой костей выделенной модели.

Само дерево (строки, перетаскивание) — entity_tree.py. Здесь — что в нём показывать и что делать по щелчку:
выделить, переименовать, перенести под другой объект, меню правой кнопки.
"""
from PyQt6 import sip
from PyQt6.QtCore import QSize, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QBrush, QColor, QIcon, QPalette
from PyQt6.QtWidgets import QHBoxLayout, QLineEdit, QMenu, QToolButton, QTreeWidgetItem, QVBoxLayout, QWidget

from ... import commands
from ...core import presets, scene_ops
from ...kit import call, qt, tr
from ...widgets.create_menu import fill_create_menu
from ...widgets.component_icons import entity_icon
from ...widgets.icons import on_theme, set_icon
from .bones import BONE, BoneBranch
from .entity_tree import ID, OFF, OFF_ALPHA, EntityTree, working

LIT = 1500                          # мс: сколько светится объект, на который указали


class HierarchyPanel(QWidget):
    """Окно «Иерархия». busy — «сейчас дерево правим мы сами»: сигналы дерева тогда не считаются щелчками человека."""
    command = pyqtSignal(object)                # команда меню (commands.py): выполнит главное окно
    focus_requested = pyqtSignal()              # двойной щелчок: показать объект в сцене
    prefab_requested = pyqtSignal()             # «Сделать префаб»
    bone_chosen = pyqtSignal(str)               # кость в ветке «Скелет»; "" — выбрали объект

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.busy = False                       # True, пока дерево меняем сами
        self.items = {}                         # {id объекта: строка дерева}
        self.closed = set()                     # свёрнутые папки: после перестройки тоже свёрнуты
        self.bones = BoneBranch()               # ветка «Скелет» выделенной модели (bones.py)
        self.tree = EntityTree()
        self.search = QLineEdit()
        self._layout()
        self.search.textChanged.connect(self._filter)
        self.tree.customContextMenuRequested.connect(self._menu)
        self.tree.itemSelectionChanged.connect(self._picked)
        self.tree.itemChanged.connect(self._renamed)
        self.tree.itemDoubleClicked.connect(lambda _item: self.focus_requested.emit())
        self.tree.dropped.connect(self._dropped)
        doc.changed.connect(lambda section, _ids: section == "scene" and self.refresh())
        doc.selected.connect(lambda section: section == "scene" and self._show_selection())
        doc.loaded.connect(self.rebuild)
        on_theme(self, lambda me: me.rebuild())
        self.rebuild()

    def _layout(self):
        """Сверху поиск и кнопка «Новая папка», под ними дерево."""
        self.search.setClearButtonEnabled(True)
        call(self.search.setPlaceholderText, tr("hierarchy.search"))
        self.tree.setIndentation(16)
        self.tree.setIconSize(QSize(16, 16))
        folder = QToolButton()
        set_icon(folder, "new_folder")
        call(folder.setToolTip, tr("folder.new"))
        folder.clicked.connect(lambda: self.command.emit(commands.ORGANIZE[0]))
        row = QHBoxLayout()
        row.setContentsMargins(8, 6, 8, 6)
        row.addWidget(self.search)
        row.addWidget(folder)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.addLayout(row)
        column.addWidget(self.tree)

    # --- данные -> дерево -----------------------------------------------------
    def refresh(self):
        """Перетаскивание меняет сцену десятки раз в секунду, а дерево при этом то же."""
        shape = self._shape()
        if shape != self.shape:
            self.rebuild()

    def _shape(self):
        """Отпечаток того, что видно в дереве: имена, родители, включённость, значки. Место и поворот сюда не входят."""
        shape = []
        for i, e in self.doc.ordered("scene"):
            shape.append((i, e["name"], e["parent"], e["active"], e["folder"], "source" in e, tuple(e["components"])))
        return shape

    def rebuild(self):
        """Построить дерево заново, сохранив свёрнутые папки и прокрутку."""
        self.busy = True
        self.shape = self._shape()
        self.closed = {i for i, item in self.items.items() if item.childCount() and not item.isExpanded()}
        scroll = self.tree.verticalScrollBar().value()
        self.bones.remember()
        self.tree.clear()
        ordered = self.doc.ordered("scene")
        scene = self.doc.data["scene"]
        self.items = {item_id: self._make_item(item_id, entity, working(scene, item_id)) for item_id, entity in ordered}
        for item_id, entity in ordered:
            self.items.get(entity["parent"], self.tree.invisibleRootItem()).addChild(self.items[item_id])
        for item_id, item in self.items.items():
            item.setExpanded(item_id not in self.closed)
        self.bones.attach(self.items)
        self._filter(self.search.text())
        self.tree.verticalScrollBar().setValue(scroll)
        self.busy = False
        self._show_selection()

    def _make_item(self, item_id, entity, on=True):
        """on — объект работает: включён сам и все, в ком он лежит. Нет — серый вместе с иконкой."""
        item = QTreeWidgetItem([entity["name"]])
        item.setData(0, ID, item_id)
        item.setFlags(item.flags() | Qt.ItemFlag.ItemIsEditable)
        font = item.font(0)
        font.setBold(entity["folder"])
        item.setFont(0, font)
        color = qt.text_color("accent") if "source" in entity else None      # копия префаба
        icon = entity_icon(entity)
        item.setData(0, OFF, not on)
        if not on:
            color = QColor(color or self.tree.palette().color(QPalette.ColorRole.Text))
            color.setAlphaF(OFF_ALPHA)
            icon = QIcon(icon.pixmap(QSize(16, 16), QIcon.Mode.Disabled))
        if color is not None:
            item.setForeground(0, color)
        item.setIcon(0, icon)
        return item

    def _filter(self, text):
        """Показать подходящие и всех их родителей."""
        text = text.strip().casefold()
        shown = set()
        for item in self.items.values():
            if text in item.text(0).casefold():
                while item is not None:
                    shown.add(item.data(0, ID))
                    item = item.parent()
        for item_id, item in self.items.items():
            item.setHidden(bool(text) and item_id not in shown)

    def _show_selection(self):
        """Выделение документа → выделение строк (без сигналов «человек выделил»)."""
        if self.busy:
            return
        self.busy = True
        self.tree.clearSelection()
        for item_id in self.doc.selection["scene"]:
            if item_id in self.items:
                self.items[item_id].setSelected(True)
        self.bones.select()
        self.busy = False
        self._reveal()

    def show_bones(self, entity, bones, chosen):
        """Скелет выделенной модели (от движка). Дерево перестраивается, только если сменились кости, а не их поза."""
        names = [(b["name"], b.get("parent")) for b in bones]
        same = (entity, names) == (self.bones.entity, [(b["name"], b.get("parent")) for b in self.bones.bones])
        self.bones.show(entity, bones, chosen)
        if same:
            self._show_selection()
        else:
            self.rebuild()

    def _reveal(self):
        """Выделили в сцене — в дереве раскрыть папки и прокрутить к объекту."""
        chosen = [i for i in self.doc.selection["scene"] if i in self.items]
        if chosen:
            self._scroll_to(self.items[chosen[-1]])

    def _scroll_to(self, item):
        """Раскрыть все папки над строкой и прокрутить к ней."""
        parent = item.parent()
        while parent is not None:
            parent.setExpanded(True)
            parent = parent.parent()
        self.tree.scrollToItem(item)

    def point(self, item_id):
        """Подсветить объект на миг, не выделяя его."""
        if item_id not in self.items:
            return
        self.search.clear()
        self._scroll_to(self.items[item_id])
        self._light(item_id, qt.theme_color("accent", 120))
        QTimer.singleShot(LIT, lambda: self._light(item_id, None))

    def _light(self, item_id, color):
        """Фон строки: цвет подсветки или обычный (None). Через LIT мс окна уже может не быть — тогда ничего."""
        if sip.isdeleted(self.tree):
            return
        if item_id in self.items:                # дерево могли перестроить
            self.tree.blockSignals(True)         # иначе дерево решит, что объект переименовали
            self.items[item_id].setBackground(0, color if color else QBrush())
            self.tree.blockSignals(False)
            self.tree.viewport().update()

    # --- действия человека -> данные ---------------------------------------------
    def _picked(self):
        """Человек выделил строки: выделить объекты в документе. Кость — выделить её модель и сказать, какую кость."""
        if self.busy:
            return
        self.busy = True
        chosen = self.tree.selectedItems()
        bone = next((i.data(0, BONE) for i in chosen if i.data(0, BONE)), "")
        if bone:
            ids = [self.bones.entity]
        else:
            ids = [i.data(0, ID) for i in chosen if i.data(0, ID)]
        self.doc.select("scene", ids)
        self.busy = False
        self.bone_chosen.emit(bone)

    def _renamed(self, item):
        """Имя строки поменяли (F2 или двойной щелчок по имени)."""
        if not self.busy:
            item_id = item.data(0, ID)
            name = item.text(0).strip()
            # чуть позже, когда Qt закроет поле ввода: правка перестраивает дерево
            QTimer.singleShot(0, lambda: self._rename(item_id, name))

    def _rename(self, item_id, name):
        """Записать новое имя в документ (пустое — не записывать) и перерисовать дерево."""
        if name and item_id in self.doc.data["scene"]:
            self.doc.patch("edit.rename", "scene", item_id, ["name"], name)
        self.rebuild()

    def _dropped(self, ids, target, place):
        """Объекты перетащили: под target (into), выше или ниже его — scene_ops.reparent, одной отменой."""
        ids = [i for i in ids if i in self.doc.data["scene"]]
        QTimer.singleShot(0, lambda: scene_ops.reparent(self.doc, ids, target, place))

    def _menu(self, pos):
        """Правая кнопка: «Создать» (внутрь объекта под мышью), префаб, переименовать, команды «Упорядочить» и «Правка»."""
        menu = QMenu(self)
        picked = self.tree.itemAt(pos)
        parent = picked.data(0, ID) if picked else None
        create = menu.addMenu(str(tr("menu.create")))
        keep = fill_create_menu(create, lambda p: presets.create(self.doc, p, parent))      # noqa: F841 — живёт до закрытия
        if picked:
            menu.addAction(str(tr("prefab.create")), self.prefab_requested.emit)
            menu.addAction(str(tr("edit.rename")), lambda: self.tree.editItem(picked, 0))
        for command in commands.ORGANIZE + commands.PREFAB + commands.EDIT:
            if picked or not command.needs_selection:
                menu.addAction(str(tr(command.key)), lambda c=command: self.command.emit(c))
        menu.exec(self.tree.viewport().mapToGlobal(pos))
