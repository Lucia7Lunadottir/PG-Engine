"""Её 12.12: «градиента нет в старых свойствах, управления Curve нету — VFX Graph и ParticleSystem сломаны в инспекторе».
Полосы градиента и кривой рисовались через qt.theme(), которого в equestria-qt-kit нет: рисование падало, поле пустое."""
from PyQt6.QtGui import QColor
from PyQt6.QtWidgets import QApplication


def _colors(widget):
    image = widget.grab().toImage()
    return {QColor(image.pixel(x, y)).name() for x in range(0, image.width(), 3) for y in range(0, image.height(), 3)}


def test_particle_gradient_and_curve_are_drawn(win):
    item = next(i for i, e in win.doc.data["scene"].items() if "Transform" in e["components"])
    win.doc.select("scene", [item])
    win.inspector.add_component("ParticleSystem")
    QApplication.processEvents()
    gradient = next(e for p, e in win.inspector.editors if p[-1] == "Colors")
    curve = next(e for p, e in win.inspector.editors if p[-1] == "SizeOverLife")
    assert len(_colors(gradient)) > 20                     # полоса от жёлтого к красному, а не пустое поле
    assert len(_colors(curve)) > 4                         # линия и точки кривой
