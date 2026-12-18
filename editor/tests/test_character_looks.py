"""Стили материала Hair и Eye: Realistic и Painted (как в Kingdom Hearts: тени не падают). Шейдеры — PgHairLight, PgEyeLight, PgEyeColor."""
import json

import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QImage, QPainter, QVector3D

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                         # noqa: F401


class Camera(OrbitCamera):
    def __init__(self, eye, at):
        super().__init__()
        self.eye, self.target = QVector3D(*eye), QVector3D(*at)

    def position(self):
        return self.eye


def iris(path):
    image = QImage(256, 256, QImage.Format.Format_RGB32)
    image.fill(QColor("#f2eee8"))
    painter = QPainter(image)
    painter.setBrush(QColor("#2f7fd8"))
    painter.drawEllipse(QPointF(128, 128), 26, 52)
    painter.setBrush(QColor("#050505"))
    painter.drawEllipse(QPointF(128, 128), 9, 18)
    painter.end()
    image.save(str(path))


def one(real, tmp_path, material):           # noqa: F811
    """Шар с материалом под большой крышей: он весь в её тени."""
    (tmp_path / "M.pgmat").write_text(json.dumps(material))
    iris(tmp_path / "Iris.png")
    real.open_project(tmp_path)
    ball = presets.make(real.doc, "sphere")
    ball["components"]["Transform"].update(Position=[0, 1, 0], Scale=[1.8, 1.8, 1.8], Rotation=[0, 125, 0])
    ball["components"]["MeshRenderer"]["Material"] = "M.pgmat"
    sun = presets.make(real.doc, "light")
    sun["components"]["Transform"]["Rotation"] = [-70, 0, 0]
    slab = presets.make(real.doc, "cube")
    slab["components"]["Transform"].update(Position=[0, 3.2, -2], Scale=[14, .2, 14])
    real.doc.reset({"scene": {"b": ball, "sun": sun, "slab": slab, "sky": presets.make(real.doc, "sky"), "floor": presets.make(real.doc, "plane")}})
    return shoot(real, Camera((0, 1.2, 4), (0, 1, 0)), 20, width=300, height=300)


def bright(image, x, y):
    found = [QColor(image.pixel(x + other_index, y + index)) for other_index in range(-6, 7, 3) for index in range(-6, 7, 3)]
    return sum(color.red() + color.green() + color.blue() for color in found) / len(found)


@built
@pytest.mark.parametrize("style", ["Hair", "Eye"])
def test_painted_takes_no_shadow(real, tmp_path, style):           # noqa: F811
    base = {"Style": style, "Color": "#c08060"} if style == "Hair" else {"Style": style}
    realistic = one(real, tmp_path, base)
    painted = one(real, tmp_path, {**base, "Look": "Painted"})
    middle = (150, 140)
    assert bright(realistic, *middle) < .75 * bright(painted, *middle), (bright(realistic, *middle), bright(painted, *middle))       # под крышей


@built
def test_eye_shows_its_iris_and_shine(real, tmp_path):            # noqa: F811
    image = one(real, tmp_path, {"Style": "Eye", "Texture": "Iris.png", "IrisSize": .1, "IrisDepth": .3, "Look": "Painted"})
    blue = sum(1 for x in range(0, 300, 3) for y in range(0, 300, 3) if (color := QColor(image.pixel(x, y))).blue() > 150 and color.blue() > color.red() + 60)
    white = sum(1 for x in range(0, 300, 2) for y in range(0, 300, 2) if min(QColor(image.pixel(x, y)).getRgb()[:3]) > 250)
    assert blue > 20 and white > 2, (blue, white)
