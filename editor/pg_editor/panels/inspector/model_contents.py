"""Что внутри модели: сетки, материалы, кости, клипы, мимика."""
from pathlib import Path

from PyQt6.QtCore import QSize, Qt
from types import SimpleNamespace

from PyQt6.QtWidgets import QFormLayout, QLabel, QPushButton, QTreeWidget, QTreeWidgetItem, QWidget

from ...core.assets import glb, model_import
from ...core.schema import Field
from ...kit import call, tr
from ...widgets.reference_fields import FileEditor
from ...widgets.icons import picture

FILE = Qt.ItemDataRole.UserRole


class ModelContents(QTreeWidget):
    def __init__(self, model, materials, open_file):
        """materials: {название: файл .pgmat}; open_file(путь) — показать материал."""
        super().__init__()
        self.setHeaderHidden(True)
        self.setIconSize(QSize(16, 16))
        self.setColumnCount(2)
        self.setMinimumHeight(320)
        try:
            inside = glb.contents(model)
        except (OSError, ValueError):
            return
        self._group("mesh", "model.meshes", [(n, f"{c:,}".replace(",", " "), None) for n, c in inside["meshes"].items()])
        names = [*inside["materials"], *inside["bare"]]
        self._group("material", "model.materials", [(n, Path(materials[n]).name if n in materials else str(tr("materials.inside")), materials.get(n)) for n in names])
        self._group("animation", "model.clips", [(n, "", None) for n in inside["clips"]])
        self._group("hero", "model.shapes", [(n, "", None) for n in inside["shapes"]])
        if inside["bones"]:
            self._group("transform", "model.bones", [], str(inside["bones"]))
        self.resizeColumnToContents(0)
        self.itemDoubleClicked.connect(lambda item, _c: item.data(0, FILE) and open_file(item.data(0, FILE)))

    def _group(self, icon, key, items, note=None):
        if not items and note is None:
            return
        top = QTreeWidgetItem(self, [str(tr(key)), note or str(len(items))])
        top.setIcon(0, picture(icon))
        for name, about, file in items:
            row = QTreeWidgetItem(top, [name, about])
            row.setData(0, FILE, file)
        top.setExpanded(len(items) <= 8)


class ExtractMaterials(QPushButton):
    """Как Extract Materials в Unity (её 12.12: «у модели нет функции импортировать материал»): материалы из файла модели —
    отдельными .pgmat (цвет, картинки), деталь без материала — белым; модель с ними связывается, их можно править."""

    def __init__(self, doc, project, key):
        super().__init__()
        self.doc, self.project, self.key = doc, Path(project), key
        call(self.setText, tr("model.extract"))
        call(self.setToolTip, tr("model.extract_tip"))
        self.clicked.connect(self._extract)

    def _extract(self):
        model = self.project / self.key
        try:
            model_import.import_model(self.project, model)
        except (OSError, ValueError) as error:
            self.setToolTip(str(error))
            return
        self.doc.patch("model.extract", "models", self.key, ["Materials"], model_import.read_settings(model)["Materials"])


class ModelMaterials(QWidget):
    """
    Общий материал модели, как Remap Materials в Unity (её 12.12: «встроить материал, чтобы был единый материал в слотах
    у разных моделей»): у каждого материала модели — свой файл .pgmat, и все объекты с этой моделью рисуются им.
    Свой слот у объекта (MeshRenderer → Материалы) всё равно главнее.
    """

    def __init__(self, doc, project, key):
        super().__init__()
        self.doc, self.key = doc, key
        rows = QFormLayout(self)
        rows.setContentsMargins(0, 0, 0, 0)
        title = QLabel()
        call(title.setText, tr("model.remap"))
        call(title.setToolTip, tr("model.remap_tip"))
        rows.addRow(title)
        try:
            inside = glb.contents(Path(project) / key)
        except (OSError, ValueError):
            return
        links = doc.data["models"][key]["Materials"]
        context = SimpleNamespace(doc=doc, project=project, item_id="", section="models", command_items=lambda: [])
        for name in [*inside["materials"], *inside["bare"]]:
            editor = FileEditor(Field(name, "file", "", options=("pgmat",)))
            editor.attach(context)
            editor.set_value(links.get(name, ""))
            editor.edited.connect(lambda value, n=name: self._link(n, value))
            rows.addRow(QLabel(name), editor)

    def _link(self, name, value):
        links = {**self.doc.data["models"][self.key]["Materials"]}
        if value:
            links[name] = value
        else:
            links.pop(name, None)
        self.doc.patch("model.remap", "models", self.key, ["Materials"], links)


def model_page(doc, project, key, open_file):
    """Виджеты «Свойств» модели под её настройками: материалы для всех объектов, «Достать материалы», что внутри."""
    return (ModelMaterials(doc, project, key), ExtractMaterials(doc, project, key),
            ModelContents(Path(project) / key, doc.data["models"][key]["Materials"], open_file))
