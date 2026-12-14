"""Как собран «Проект»: виды файлов (плитки и список) и полоска сверху. Поведение — в panel.py (ProjectPanel).

Функции получают панель и кладут созданное в её поля: panel.tree, panel.tiles, panel.search…
"""
from PyQt6.QtCore import Qt
from PyQt6.QtGui import QAction
from PyQt6.QtWidgets import QAbstractItemView, QComboBox, QHBoxLayout, QLabel, QLineEdit, QSlider, QToolButton

from ...kit import call, tr
from ...widgets.icons import set_icon
from .drop_mark import DropMark, MarkingDelegate
from .drops import ProjectDrops
from .file_ops import FileOps
from .selection import FileSelection
from .views import RenameDelegate

SORTS = {
    "name": (0, Qt.SortOrder.AscendingOrder),
    "type": (2, Qt.SortOrder.AscendingOrder),
    "date": (3, Qt.SortOrder.DescendingOrder),        # новые сверху
}


def setup_views(panel):
    """Плитки и список файлов: одна модель на двоих, перетаскивание, переименование, меню, двойной щелчок."""
    panel.tree.setHeaderHidden(True)
    panel.tree.setModel(panel.model)
    for column in (1, 2, 3):
        panel.tree.hideColumn(column)
    panel.tiles.setModel(panel.model)
    panel.resize_tiles(56)
    mark = DropMark(panel)
    panel.drops = ProjectDrops(panel, mark)
    panel.selection = FileSelection(panel)
    panel.drops.watch(panel.folders)          # и на папку слева можно бросить
    panel.folders.setItemDelegate(MarkingDelegate(panel.folders, mark))
    panel.drops.files.connect(lambda paths, place: panel.files_dropped.emit(paths, str(panel._folder_at(*place))))
    panel.drops.entities.connect(panel.entity_dropped)
    panel.ops = FileOps(panel)                # копировать, вырезать, вставить, удалить, переложить мышью
    panel.ops.failed.connect(panel.failed)
    panel.ops.deleted.connect(panel.deleted)
    panel.drops.inside.connect(lambda paths, place: panel.ops.move(paths, panel._folder_at(*place)))
    for view in (panel.tree, panel.tiles):
        view.setEditTriggers(QAbstractItemView.EditTrigger.EditKeyPressed)
        view.setDragEnabled(True)           # префаб можно перетащить в сцену
        view.setDragDropMode(QAbstractItemView.DragDropMode.DragOnly)
        view.setDefaultDropAction(Qt.DropAction.CopyAction)
        panel.drops.watch(view)              # а объект из дерева сцены — сюда: станет префабом
        panel.ops.attach(view)
        view.setItemDelegate(RenameDelegate(view, mark))
        panel.selection.attach(view)
        view.itemDelegate().finished.connect(panel._named)
        view.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        view.customContextMenuRequested.connect(lambda pos, v=view: panel._menu(v, pos))
        view.doubleClicked.connect(lambda index, v=view: panel._open(v, index))
        panel.views.addWidget(view)


def build_bar(panel):
    """Полоска сверху: вверх, где мы, поиск, сортировка, плитки/список, размер плиток."""
    row = QHBoxLayout()
    row.setContentsMargins(8, 4, 8, 4)
    row.setSpacing(8)
    panel.up = QToolButton()
    panel.where = QLabel()                   # путь открытой папки
    panel.sort = QComboBox()
    panel.search = QLineEdit()
    size = QSlider(Qt.Orientation.Horizontal)
    panel.search.setClearButtonEnabled(True)
    panel.search.setMaximumWidth(240)
    call(panel.search.setPlaceholderText, tr("hierarchy.search"))
    panel.search.textChanged.connect(panel._find)
    size.setRange(32, 96)
    size.setValue(56)
    size.setFixedWidth(90)
    size.valueChanged.connect(panel.resize_tiles)
    set_icon(panel.up, "up")
    call(panel.up.setToolTip, tr("project.up"))
    panel.up.clicked.connect(lambda: panel.enter(panel.folder.parent))
    for name in SORTS:
        call(panel.sort.addItem, tr(f"project.sort_{name}"), name)
    call(panel.sort.setToolTip, tr("project.sort"))
    panel.sort.activated.connect(lambda i: panel._sort(panel.sort.itemData(i)))
    panel.tiles_action = QAction(panel, checkable=True)
    set_icon(panel.tiles_action, "grid")
    call(panel.tiles_action.setToolTip, tr("project.tiles"))
    panel.tiles_action.toggled.connect(panel._show_tiles)
    tiles = QToolButton()
    tiles.setObjectName("tool")
    tiles.setDefaultAction(panel.tiles_action)
    row.addWidget(panel.up)
    row.addWidget(panel.where, 1)
    row.addWidget(panel.search)
    row.addWidget(panel.sort)
    row.addWidget(tiles)
    row.addWidget(size)
    return row
