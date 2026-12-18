"""Окно «Кости спрайта»: кости Bone2D рисуют мышью прямо по картинке спрайта со SpriteSkin. Окно — на C#
(engine/src/PG.Editor/Bones/SpriteBonesWindow.cs); здесь — что ему показать и правки сцены (каждая — одна отмена Ctrl+Z).

Координаты: окно говорит в пикселях куска картинки (от левого верхнего угла куска), сцена — в метрах спрайта (от опоры,
y вверх). Поза привязки кости (RestPosition, RestAngle) — в метрах спрайта; по ней движок считает, как кость гнёт картинку."""
import math
from pathlib import Path

from PyQt6.QtCore import QObject
from PyQt6.QtGui import QImageReader

from ..core import presets

SCENE = "scene"


class Pose:
    """Место и поворот на плоскости (2D): точка, угол в градусах, масштаб по осям."""

    def __init__(self, x=0.0, y=0.0, angle=0.0, scale_x=1.0, scale_y=1.0):
        self.x, self.y, self.angle, self.scale_x, self.scale_y = x, y, angle, scale_x, scale_y

    @classmethod
    def of(cls, record):
        transform = record["components"].get("Transform", {})
        position = transform.get("Position", [0, 0, 0])
        scale = transform.get("Scale", [1, 1, 1])
        return cls(position[0], position[1], transform.get("Rotation", [0, 0, 0])[2], scale[0], scale[1])

    def then(self, child):
        """Поза ребёнка child (заданная относительно этой) — в координатах, где задана эта."""
        turn = math.radians(self.angle)
        x, y = child.x * self.scale_x, child.y * self.scale_y
        return Pose(self.x + x * math.cos(turn) - y * math.sin(turn), self.y + x * math.sin(turn) + y * math.cos(turn),
                    self.angle + child.angle, self.scale_x * child.scale_x, self.scale_y * child.scale_y)

    def inside(self, x, y, angle):
        """Точка и угол (в координатах, где задана эта поза) — относительно этой позы."""
        turn = math.radians(-self.angle)
        dx, dy = x - self.x, y - self.y
        return ((dx * math.cos(turn) - dy * math.sin(turn)) / self.scale_x, (dx * math.sin(turn) + dy * math.cos(turn)) / self.scale_y,
                angle - self.angle)


class SpriteBonesLink(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.chosen = ""                # кость, от конца которой растёт следующая; пусто — от самого спрайта

    @property
    def doc(self):
        return self.window.doc

    @property
    def scene(self):
        return self.doc.data[SCENE]

    def open(self, id=None):
        if id:
            self.doc.select(SCENE, [id])
        self.window.extensions.windows.open_dialog("bones")
        return self.sprite()

    def sprite(self):
        """Спрайт со SpriteSkin, к которому относится выделенное: он сам или его кость (идём вверх по родителям)."""
        for chosen in self.doc.selection[SCENE]:
            item_id = chosen
            while item_id in self.scene:
                if "SpriteSkin" in self.scene[item_id]["components"]:
                    return item_id
                item_id = self.scene[item_id].get("parent")
        return ""

    def bones(self, sprite):
        """Кости спрайта по порядку обхода (как их собирает движок): [(id, поза в метрах спрайта)]."""
        found = []

        def walk(parent, pose):
            for item_id, record in sorted(((key, value) for key, value in self.scene.items() if value.get("parent") == parent),
                                          key=lambda pair: pair[1].get("order", 0)):
                here = pose.then(Pose.of(record))
                if "Bone2D" in record["components"]:
                    found.append((item_id, here))
                walk(item_id, here)

        walk(sprite, Pose())
        return found

    def piece(self, sprite):
        """Кусок картинки спрайта: путь, размер картинки, угол и размер куска в пикселях, опора, пикселей на метр, развороты."""
        values = self.scene[sprite]["components"].get("SpriteRenderer", {})
        picture = values.get("Sprite", "")
        project = self.window.workspace.project
        reader = QImageReader(str(Path(project) / picture)) if project and picture else None
        size = reader.size() if reader else None
        whole = (size.width(), size.height()) if size and size.isValid() else (0, 0)
        corner, extent, pivot = values.get("RectPosition", [0, 0]), values.get("RectSize", [0, 0]), values.get("Pivot", [.5, .5])
        cut = next((row for row in (self.doc.data["textures"].get(picture, {}).get("Sprites") or []) if row.get("Name") == values.get("Slice")), None)
        if cut:
            corner, extent, pivot = cut["Position"], cut["Size"], cut.get("Pivot", [.5, .5])
        if extent[0] <= 0 or extent[1] <= 0:
            corner, extent = [0, 0], list(whole)
        return {"picture": picture, "width": whole[0], "height": whole[1], "corner": list(corner), "size": list(extent), "pivot": list(pivot),
                "per_unit": max(.01, values.get("PixelsPerUnit", 100)), "flip_x": values.get("FlipX", False), "flip_y": values.get("FlipY", False)}

    def to_meters(self, piece, x, y):
        across, up = x / max(piece["size"][0], 1), 1 - y / max(piece["size"][1], 1)
        if piece["flip_x"]:
            across = 1 - across
        if piece["flip_y"]:
            up = 1 - up
        return ((across - piece["pivot"][0]) * piece["size"][0] / piece["per_unit"], (up - piece["pivot"][1]) * piece["size"][1] / piece["per_unit"])

    def to_pixels(self, piece, x, y):
        across, up = x * piece["per_unit"] / max(piece["size"][0], 1) + piece["pivot"][0], y * piece["per_unit"] / max(piece["size"][1], 1) + piece["pivot"][1]
        if piece["flip_x"]:
            across = 1 - across
        if piece["flip_y"]:
            up = 1 - up
        return [across * piece["size"][0], (1 - up) * piece["size"][1]]

    def state(self):
        """Что показать: спрайт, кусок его картинки и кости (в пикселях куска, в позе привязки). Пусто — спрайта нет."""
        sprite = self.sprite()
        if not sprite:
            return {"sprite": "", "name": "", "piece": None, "bones": [], "chosen": ""}
        piece = self.piece(sprite)
        bones = []
        for item_id, _ in self.bones(sprite):
            bone = self.scene[item_id]["components"]["Bone2D"]
            x, y = bone.get("RestPosition", [0, 0])
            turn, length = math.radians(bone.get("RestAngle", 0)), bone.get("Length", 1)
            bones.append({"id": item_id, "name": self.scene[item_id].get("name", ""), "start": self.to_pixels(piece, x, y),
                          "end": self.to_pixels(piece, x + length * math.cos(turn), y + length * math.sin(turn))})
        if self.chosen not in {bone["id"] for bone in bones}:
            self.chosen = ""
        return {"sprite": sprite, "name": self.scene[sprite].get("name", ""), "piece": piece, "bones": bones, "chosen": self.chosen}

    def choose(self, id):
        self.chosen = id if id in self.scene and "Bone2D" in self.scene[id]["components"] else ""
        return self.chosen

    def add(self, start, end):
        """Кость от start до end (пиксели куска): ребёнок выбранной кости, иначе спрайта. Становится выбранной — следующая растёт от неё."""
        sprite = self.sprite()
        if not sprite:
            return ""
        piece = self.piece(sprite)
        (x, y), (end_x, end_y) = self.to_meters(piece, *start), self.to_meters(piece, *end)
        length = math.hypot(end_x - x, end_y - y)
        if length < 1e-3:
            return ""
        angle = math.degrees(math.atan2(end_y - y, end_x - x))
        parent = self.chosen if self.chosen in self.scene else sprite
        rests = dict(self.bones(sprite))
        local_x, local_y, local_angle = (self._rest(parent) if parent in rests else Pose()).inside(x, y, angle)
        item = presets.make(self.doc, "bone_2d", parent)
        item["name"] = f"Bone {len(rests) + 1}"
        item["components"]["Transform"].update(Position=[round(local_x, 5), round(local_y, 5), 0], Rotation=[0, 0, round(local_angle, 4)])
        item["components"]["Bone2D"].update(Length=round(length, 5), RestPosition=[round(x, 5), round(y, 5)], RestAngle=round(angle, 4))
        self.chosen = presets.add(self.doc, item)
        return self.chosen

    def _rest(self, bone):
        values = self.scene[bone]["components"]["Bone2D"]
        position = values.get("RestPosition", [0, 0])
        return Pose(position[0], position[1], values.get("RestAngle", 0))

    def delete(self):
        """Удалить выбранную кость вместе с её детьми."""
        if self.chosen not in self.scene:
            return False
        self.doc.delete("bones.delete_edit", SCENE, [self.chosen])
        self.chosen = ""
        return True

    def rebind(self):
        """Привязать заново: нынешняя поза костей становится позой покоя (кости подвинули в сцене — картинка снова ровная)."""
        changes = {}
        for item_id, pose in self.bones(self.sprite()):
            record = self.doc.copy(SCENE, item_id)
            record["components"]["Bone2D"].update(RestPosition=[round(pose.x, 5), round(pose.y, 5)], RestAngle=round(pose.angle, 4))
            changes[item_id] = record
        if changes:
            self.doc.edit("bones.rebind_edit", SCENE, changes)
        return len(changes)

    def reset(self):
        """Вернуть кости в позу покоя: картинка снова такая, как её нарисовали."""
        sprite = self.sprite()
        changes = {}
        for item_id, _ in self.bones(sprite):
            record = self.doc.copy(SCENE, item_id)
            parent = record.get("parent")
            values = record["components"]["Bone2D"]
            x, y = values.get("RestPosition", [0, 0])
            local_x, local_y, local_angle = (self._rest(parent) if parent != sprite and parent in self.scene and "Bone2D" in self.scene[parent]["components"]
                                             else Pose()).inside(x, y, values.get("RestAngle", 0))
            transform = record["components"]["Transform"]
            transform.update(Position=[round(local_x, 5), round(local_y, 5), transform.get("Position", [0, 0, 0])[2]],
                             Rotation=[0, 0, round(local_angle, 4)], Scale=[1, 1, 1])
            changes[item_id] = record
        if changes:
            self.doc.edit("bones.reset_edit", SCENE, changes)
        return len(changes)
