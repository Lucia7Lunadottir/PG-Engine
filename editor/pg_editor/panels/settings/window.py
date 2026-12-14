"""Окно «Настройки»: слева страницы, сверху поиск, справа поля."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QDialog, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QPushButton, QScrollArea, QTreeWidget, QTreeWidgetItem, QVBoxLayout, QWidget

from ...core import component_ops, presets, project_settings, schema
from ...kit import call, tr
from ...widgets.field_menu import FieldMenu
from ...widgets.fields import EDITORS
from .pages import EMBED, GROUPS, LINK, PROJECT, matching_fields, words

PAGE = Qt.ItemDataRole.UserRole


class SettingsWindow(QDialog):
    changed = pyqtSignal(dict)          # настройки проекта поменялись
    link = pyqtSignal(str)              # открыть другое окно

    def __init__(self, doc, project, parent=None):
        super().__init__(parent)
        self.doc = doc
        self.project = project
        self.values = project_settings.load(project)
        self.page = None
        self.editors = {}
        self.makers = {}                # имя страницы EMBED -> что на ней показать (окно целиком); дают снаружи
        call(self.setWindowTitle, tr("settings.title"))
        self.resize(860, 560)
        self.search = QLineEdit()
        self.list = QTreeWidget()
        self.body = QScrollArea()
        call(self.search.setPlaceholderText, tr("settings.search"))
        self.search.textChanged.connect(self._filter)
        self.list.setHeaderHidden(True)
        self.list.setFixedWidth(250)
        self.list.currentItemChanged.connect(lambda item, _old: item and item.data(0, PAGE) and self.show_page(item.data(0, PAGE)))
        self.body.setWidgetResizable(True)
        column = QVBoxLayout(self)
        row = QHBoxLayout()
        column.addWidget(self.search)
        row.addWidget(self.list)
        row.addWidget(self.body, 1)
        column.addLayout(row, 1)
        doc.changed.connect(self._doc_changed)
        doc.loaded.connect(self._rebuild)
        self._fill()

    # полям нужен тот, кто знает документ и выделенный объект
    @property
    def item_id(self):
        return self._item()

    # --- список страниц ----------------------------------------------------------------
    def _fill(self):
        for key, pages in GROUPS.items():
            top = QTreeWidgetItem(self.list, [str(tr(key))])
            top.setFlags(Qt.ItemFlag.ItemIsEnabled)
            for page in pages:
                QTreeWidgetItem(top, [str(tr(page.title))]).setData(0, PAGE, page)
        self.list.expandAll()
        self.list.setCurrentItem(self.list.topLevelItem(0).child(0))

    def items(self):
        for i in range(self.list.topLevelItemCount()):
            top = self.list.topLevelItem(i)
            yield from (top.child(k) for k in range(top.childCount()))

    def choose(self, name):
        """Показать страницу по имени."""
        self.search.clear()
        for item in self.items():
            if item.data(0, PAGE).name == name:
                self.list.setCurrentItem(item)

    def _filter(self, text):
        text = text.strip().casefold()
        for item in self.items():
            item.setHidden(text not in words(item.data(0, PAGE), tr))
        for i in range(self.list.topLevelItemCount()):
            top = self.list.topLevelItem(i)
            top.setHidden(all(top.child(k).isHidden() for k in range(top.childCount())))
        shown = [i for i in self.items() if not i.isHidden()]
        if shown and self.list.currentItem() not in shown:
            self.list.setCurrentItem(shown[0])
        elif self.page:
            self._rebuild()

    # --- страница ---------------------------------------------------------------------------
    def _item(self):
        """Объект сцены, на котором висит компонент этой страницы."""
        name = self.page.name if self.page else ""
        return next((i for i, e in self.doc.data["scene"].items() if name in e["components"]), None)

    def show_page(self, page):
        self.page = page
        self._rebuild()

    def _rebuild(self):
        if not self.page:
            return
        inside = QWidget()
        column = QVBoxLayout()
        self.editors = {}
        inside.setObjectName("inspectorPage")
        inside.setLayout(column)
        column.setContentsMargins(18, 14, 18, 14)
        column.setSpacing(12)
        self._text(column, self.page.title, "cardTitle")
        self._text(column, f"{self.page.title}_hint", "hint")
        if self.page.kind == EMBED and self.page.name in self.makers:
            column.addWidget(self.makers[self.page.name](), 1)      # само окно, а не кнопка «Открыть» (её просьба 10.12)
        elif self.page.kind in (LINK, EMBED):
            self._button(column, "settings.open", lambda: self.link.emit(self.page.name))
        elif self.page.kind != PROJECT and self._item() is None:
            self._text(column, "settings.absent", "hint")
            self._button(column, "settings.add", self._add)
        else:
            column.addLayout(self._fields())
            self._show()
        if self.page.kind != EMBED:
            column.addStretch()
        old = self.body.takeWidget()
        self.body.setWidget(inside)
        if old:
            old.hide()
            old.deleteLater()           # не сразу: сигнал мог прийти от виджета внутри

    def _text(self, column, key, look):
        label = QLabel()
        label.setObjectName(look)
        label.setWordWrap(True)
        call(label.setText, tr(key))
        column.addWidget(label)

    def _button(self, column, key, slot):
        button = QPushButton()
        call(button.setText, tr(key))
        button.clicked.connect(lambda _=False: slot())
        column.addWidget(button, 0, Qt.AlignmentFlag.AlignLeft)

    def _fields(self):
        form = QFormLayout()
        form.setVerticalSpacing(10)
        wanted = matching_fields(self.page, self.search.text().strip().casefold())
        for field in self.page.fields:
            if field.kind == "header" and not wanted:
                title = QLabel(schema.label(field.name))
                title.setObjectName("cardTitle")
                form.addRow(title)
            elif field.kind in EDITORS and (not wanted or field.name in wanted):
                editor = EDITORS[field.kind](field)
                editor.attach(self)
                editor.edited.connect(lambda value, name=field.name: self._edit(name, value))
                label = editor.label()
                FieldMenu(editor, label, lambda f=field: self._current().get(f.name, f.default))
                form.addRow(label, editor)
                self.editors[field.name] = editor
        self.form = form
        return form

    def _current(self):
        if self.page.kind == PROJECT:
            return self.values[self.page.name]
        item = self._item()
        return self.doc.data["scene"][item]["components"][self.page.name] if item else {}

    def _show(self):
        now = self._current()
        for name, editor in self.editors.items():
            editor.set_value(now.get(name, editor.field.default))
            self.form.setRowVisible(editor, schema.visible(editor.field, now))

    # --- правка ----------------------------------------------------------------------------------
    def _edit(self, name, value):
        if self.page.kind == PROJECT:
            self.values = {**self.values, self.page.name: {**self.values[self.page.name], name: value}}
            self.changed.emit(self.values)
            self._show()
        elif item := self._item():
            component_ops.write(self.doc, [item], self.page.name, {name: value})

    def _add(self):
        presets.create(self.doc, self.page.preset)

    def _doc_changed(self, section, _ids):
        if section != "scene" or not self.page or self.page.kind in (PROJECT, LINK, EMBED):
            return
        # объект появился или исчез — страница другая; иначе только обновить числа
        if bool(self.editors) == (self._item() is not None):
            self._show()
        else:
            self._rebuild()
