"""Пункты «Импорт карты высот…» и «Экспорт карты высот…» в меню компонента Terrain (core/heightmaps.py)."""
from pathlib import Path

from PyQt6.QtWidgets import QDialog, QDialogButtonBox, QDoubleSpinBox, QFileDialog, QFormLayout, QMessageBox

from ...core.land import heightmaps, terrain
from ...kit import call, tr

DEFAULT_RANGE = (0.0, 50.0)


class RangeDialog(QDialog):
    """Какие метры у чёрного и у белого."""

    def __init__(self, parent, low, high):
        super().__init__(parent)
        call(self.setWindowTitle, tr("heightmap.range"))
        form = QFormLayout(self)
        self.low = QDoubleSpinBox()
        self.high = QDoubleSpinBox()
        for box, value, key in ((self.low, low, "heightmap.low"), (self.high, high, "heightmap.high")):
            box.setRange(-10000, 10000)
            box.setDecimals(4)                  # столько же, сколько PNG помнит: обратный импорт точный
            box.setSuffix(" m")
            box.setValue(value)
            form.addRow(str(tr(key)), box)
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Ok | QDialogButtonBox.StandardButton.Cancel)
        buttons.accepted.connect(self.accept)
        buttons.rejected.connect(self.reject)
        form.addRow(buttons)

    def values(self):
        return self.low.value(), self.high.value()


def _folder(doc):
    return str(Path(doc.path).parent) if doc.path else ""


def import_heightmap(parent, doc, ids):
    path, _ = QFileDialog.getOpenFileName(parent, str(tr("component.heightmap_import")), _folder(doc), heightmaps.FILTER)
    if not path:
        return
    try:
        known = heightmaps.range_of(path)
    except heightmaps.HeightmapError:
        return QMessageBox.warning(parent, str(tr("component.heightmap_import")), str(tr("heightmap.broken")))
    dialog = RangeDialog(parent, *(known or DEFAULT_RANGE))
    if dialog.exec() != QDialog.DialogCode.Accepted:
        return
    apply(doc, ids, path, *dialog.values())


def apply(doc, ids, path, low, high):
    """Одна отмена на все выбранные земли."""
    scene = doc.data["scene"]
    changes = {}
    for item_id in ids:
        values = scene[item_id]["components"].get("Terrain")
        if values is None:
            continue
        heights = heightmaps.read(path, terrain.side_of(values), low, high)
        changes[item_id] = {**scene[item_id], "components": {**scene[item_id]["components"], "Terrain": {**values, "Heights": terrain.encoded(heights)}}}
    if changes:
        doc.edit(tr("component.heightmap_import"), "scene", changes)


def export_heightmap(parent, doc, ids):
    """Выбрано несколько земель — сохраняется последняя."""
    values = doc.data["scene"][ids[-1]]["components"]["Terrain"]
    path, _ = QFileDialog.getSaveFileName(parent, str(tr("component.heightmap_export")), _folder(doc), heightmaps.FILTER)
    if not path:
        return
    if not path.lower().endswith((".png", ".raw", ".r16")):
        path += ".png"
    low, high = heightmaps.write(path, terrain.heights_of(values["Heights"], terrain.side_of(values)))
    QMessageBox.information(parent, str(tr("component.heightmap_export")), str(tr("heightmap.saved", f"{low:.2f}", f"{high:.2f}")))


ACTIONS = {"heightmap_import": import_heightmap, "heightmap_export": export_heightmap}       # пункт меню -> что делать
