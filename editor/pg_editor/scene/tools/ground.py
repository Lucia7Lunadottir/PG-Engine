"""Инструменты, которые работают по земле: зоны света, кисть, линейка."""
import math
import random

from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QPen, QVector3D

from ...core import presets, scene_ops, transforms as tf
from ...core.schema import Field
from ...kit import qt
from ..drawers import circle
from .base import Tool


class GroundDragTool(Tool):
    """Общее: тянем по земле от одной точки до другой."""

    def __init__(self, context):
        super().__init__(context)
        self.a = self.b = None
        self.dragging = False

    def press(self, pos, _additive):
        self.a = self.b = self.ctx.ground(pos)
        self.dragging = self.a is not None

    def move(self, pos):
        if self.dragging:
            point = self.ctx.ground(pos)
            self.b = self.b if point is None else point

    def release(self, pos):
        self.move(pos)
        self.dragging = False

    def cancel(self):
        self.a = self.b = None
        self.dragging = False

    def line(self, p, points, color, width=2.0):
        p.setPen(QPen(color, width))
        for segment in self.ctx.projector().polyline(points):
            p.drawLine(*segment)


class ZoneTool(GroundDragTool):
    """Нарисовать на земле прямоугольник: зона света или темноты."""
    name = "zone"
    shortcut = "Z"
    options = (Field("Mode", "enum", "Light", options=("Light", "Darkness")),
               Field("Height", "float", 4.0, min=.1, max=1000))
    MIN = .2

    def release(self, pos):
        super().release(pos)
        a = self.a
        b = self.b
        self.cancel()
        if a is None or abs(a.x() - b.x()) < self.MIN or abs(a.z() - b.z()) < self.MIN:
            return
        height = self.values["Height"]
        item = presets.make(self.ctx.doc, "light_zone" if self.values["Mode"] == "Light" else "dark_zone")
        item["components"]["Transform"]["Position"] = tf.numbers((a + b) / 2 + QVector3D(0, height / 2, 0))
        item["components"]["LightZone"]["Size"] = tf.numbers(
            QVector3D(abs(a.x() - b.x()), height, abs(a.z() - b.z())))
        presets.add(self.ctx.doc, item)

    def paint(self, p):
        if self.a is not None:
            a = self.a
            b = self.b
            self.line(p, self.ctx.draped([a, QVector3D(b.x(), 0, a.z()), b, QVector3D(a.x(), 0, b.z()), a]), qt.theme_color("accent"))


class MeasureTool(GroundDragTool):
    """Линейка: расстояние по земле в метрах."""
    name = "measure"
    shortcut = "M"

    def paint(self, p):
        if self.a is None:
            return
        self.line(p, [self.a, self.b], QColor("#f9e2af"), 2.5)
        if at := self.ctx.projector().point((self.a + self.b) / 2):
            p.drawText(at + QPointF(10, -10), f"{(self.b - self.a).length():.2f} m")


class BrushTool(Tool):
    """Рассыпать копии выделенного: лес, камни, цветы. Весь мазок — одна отмена."""
    name = "brush"
    shortcut = "B"
    options = (Field("Radius", "float", 4.0, min=.1, max=200), Field("Spacing", "float", 1.5, min=.1, max=100),
               Field("RandomScale", "float", .3, min=0, max=.9))
    TRIES = 12

    def __init__(self, context, rng=None):
        super().__init__(context)
        self.rng = rng or random.Random()
        self.cursor = None
        self.sample = None
        self.folder = None
        self.placed = []

    def press(self, pos, additive):
        ids = scene_ops.movable(self.ctx.doc, self.ctx.doc.selection["scene"])
        if not ids or additive:                 # нечего рассыпать — выбираем образец
            hit = self.ctx.pick(pos)
            self.ctx.doc.select("scene", [hit] if hit else [])
            return
        self.sample = ids[-1]
        self.folder = None
        self.placed = []
        self.move(pos)

    def move(self, pos):
        self.cursor = self.ctx.ground(pos, snap=False)
        if self.sample is None or self.cursor is None:
            return
        for _ in range(self.TRIES):
            angle = self.rng.uniform(0, math.tau)
            r = self.values["Radius"] * math.sqrt(self.rng.random())
            point = self.ctx.on_ground(self.cursor.x() + math.cos(angle) * r, self.cursor.z() + math.sin(angle) * r)
            if all((point - other).length() >= self.values["Spacing"] for other in self.placed):
                self._place(point)

    def _place(self, point):
        doc = self.ctx.doc
        if self.folder is None:
            doc.undo.beginMacro("tool.brush")
            self.folder = presets.add(doc, presets.make_folder(doc, doc.data["scene"][self.sample]["name"] + " ×"))
        self.placed.append(point)
        new = doc.duplicate("tool.brush", "scene", [self.sample])[self.sample]
        item = tf.with_parent(self.ctx.scene, new, self.folder)
        t = item["components"]["Transform"]
        spread = self.values["RandomScale"]
        k = self.rng.uniform(1 - spread, 1 + spread)
        t["Scale"] = [round(v * k, 5) for v in t["Scale"]]
        t["Rotation"] = [t["Rotation"][0], round(self.rng.uniform(0, 360), 2), t["Rotation"][2]]
        t["Position"] = tf.numbers(point + QVector3D(0, tf.half_height(self.ctx.scene, self.sample) * k, 0))
        doc.edit("tool.brush", "scene", {new: item})

    def release(self, _pos):
        if self.folder is not None:
            self.ctx.doc.undo.endMacro()
            self.ctx.doc.select("scene", [i for i in [self.sample] if i in self.ctx.scene])      # можно сразу сделать ещё мазок
        self.sample = self.folder = None

    def cancel(self):
        self.release(None)
        self.cursor = None

    def paint(self, p):
        if self.cursor is not None:
            p.setPen(QPen(qt.theme_color("accent"), 2))
            for line in self.ctx.projector().polyline(self.ctx.draped(circle(self.cursor, self.values["Radius"]))):
                p.drawLine(*line)
