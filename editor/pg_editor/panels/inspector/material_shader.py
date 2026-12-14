"""Шейдер материала одним списком: встроенные (Lit, Toon, Skin…) и шейдеры проекта (.pgshader — граф, .pgsl — код) вместе.
В записи материала это два поля: Style — встроенный, Shader — файл шейдера (пусто — встроенный)."""
from pathlib import Path

from PyQt6.QtWidgets import QLabel

from ...core import schema
from ...kit import call, tr
from ...widgets.search_combo import SearchCombo
from .component_card import LABEL_WIDTH, ComponentCard

BUILT_IN = "built-in:"          # строка списка: встроенный шейдер, а не файл


class MaterialShaderCard(ComponentCard):
    def _field(self, field, context):
        if field.name == "Style":
            return                                      # он — строка того же списка
        if field.name != "Shader":
            return super()._field(field, context)
        # шейдеров бывает много: печатаешь — список сужается
        self.context = context
        self.shader = SearchCombo()
        self.shader.picked.connect(self._chosen)
        label = QLabel(schema.label("Shader"))
        label.setFixedWidth(LABEL_WIDTH)
        call(label.setToolTip, tr("material.shader_tip"))
        self.form.addRow(label, self.shader)

    def _styles(self):
        return next(f.options for f in self.group.fields if f.name == "Style")

    def _files(self):
        project = getattr(self.context, "project", None)
        if not project:
            return []
        root = Path(project)
        return sorted(p.relative_to(root).as_posix() for p in (*root.rglob("*.pgshader"), *root.rglob("*.pgsl"))
                      if not any(part.startswith(".") for part in p.relative_to(root).parts))

    def show_values(self, item):
        super().show_values(item)
        files = self._files()
        now = self.values.get("Shader", "")
        self.shader.blockSignals(True)
        self.shader.clear()
        for style in self._styles():
            self.shader.addItem(f"{style}  ({tr('material.built_in')})", BUILT_IN + style)
        if files or now:
            self.shader.insertSeparator(self.shader.count())
        for file in dict.fromkeys([*files, *([now] if now else [])]):
            self.shader.addItem(Path(file).stem + (f"  ({tr('material.code_shader')})" if file.endswith(".pgsl") else ""), file)
        self.shader.setCurrentIndex(self.shader.findData(now if now else BUILT_IN + self.values.get("Style", "Lit")))
        self.shader.blockSignals(False)

    def _chosen(self, index):
        data = self.shader.itemData(index)
        if data.startswith(BUILT_IN):
            self.ready_set.emit(self.group.path, {"Shader": "", "Style": data.removeprefix(BUILT_IN)})
        else:
            self.edited.emit((*self.group.path, "Shader"), data)
