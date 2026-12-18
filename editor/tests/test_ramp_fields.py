"""Её 12.12: «градиента нет в старых свойствах, управления Curve нету — VFX Graph и ParticleSystem сломаны в инспекторе».
Полосы градиента и кривой рисовались через qt.theme(), которого в equestria-qt-kit нет: рисование падало, поле пустое."""
from PyQt6.QtGui import QColor
from PyQt6.QtWidgets import QApplication
from helpers import editors


def _colors(widget):
    image = widget.grab().toImage()
    return {QColor(image.pixel(x, y)).name() for x in range(0, image.width(), 3) for y in range(0, image.height(), 3)}


def test_particle_gradient_and_curve_are_drawn(win):
    item = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Transform" in entity["components"])
    win.doc.select("scene", [item])
    win.inspector.add_component("ParticleSystem")
    QApplication.processEvents()
    gradient = next(field_editor for path, field_editor in editors(win) if path[-1] == "Colors")
    curve = next(field_editor for path, field_editor in editors(win) if path[-1] == "SizeOverLife")
    assert len(_colors(gradient)) > 20                     # полоса от жёлтого к красному, а не пустое поле
    assert len(_colors(curve)) > 4                         # линия и точки кривой


def test_curve_points_can_be_set_exactly(win):
    """Её 12.12: «Curves неудобный, нельзя настроить плотно» — у выбранной точки числа «Время» и «Значение», и большое окно."""
    item = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Transform" in entity["components"])
    win.doc.select("scene", [item])
    win.inspector.add_component("ParticleSystem")
    curve = next(field_editor for path, field_editor in editors(win) if path[-1] == "SizeOverLife")
    values = lambda: win.doc.data["scene"][item]["components"]["ParticleSystem"]["SizeOverLife"]      # noqa: E731
    curve.strip.chosen = 0
    curve.numbers.show_chosen()
    curve.numbers.value.setValue(.35)                                     # первая точка — ровно 0,35
    assert values()[0][1] == .35
    curve.strip.chosen = len(curve.strip.keys) - 1
    curve.numbers.show_chosen()
    curve.numbers.time.setValue(.8)                                       # последняя — на 0,8 жизни
    assert values()[-1][0] == .8
    curve.open_wide()
    wide = curve.wide
    wide.strip.chosen = 0
    wide.numbers.show_chosen()
    assert wide.numbers.value.value() == .35                              # окно видит те же точки
    wide.numbers.value.setValue(.5)
    assert values()[0][1] == .5 and curve.strip.keys[0][1] == .5          # правка из окна — сразу в данных и в поле
    curve.grab().save("/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/35f8eb1c-a27a-4943-afec-ce68d8c3d3ee/scratchpad/curve_field.png")
    wide.close()
