"""Команды пульта для карточки Terrain в новых «Свойствах» (PG.Editor/Inspector/TerrainCard.cs).
То же, что делает старая карточка (panels/inspector/terrain_card.py), — одна логика для обеих."""
from pathlib import Path

import numpy as np
from PyQt6.QtGui import QImage

from ..core import terrain, terrain_layers
from ..kit import tr
from ..panels.inspector import heightmap_files
from ..panels.inspector.terrain_pages import shape_icon
from .remote_base import RemoteError, command, edit

ICONS = Path.home() / ".cache/pg-engine/brushes"      # картинки форм кисти: рисуются один раз


class TerrainCommands:
    def _terrain(self, id):
        item = self.doc.data["scene"].get(id)
        if item is None or "Terrain" not in item["components"]:
            raise RemoteError(f"{id} has no Terrain")
        return item["components"]["Terrain"]

    @command
    def translate(self, keys):
        """Texts of the editor in its language: {key: text}."""
        return {key: str(tr(key)) for key in keys}

    @command
    def use_tool(self, name, values):
        """Take a scene tool with these values (the terrain brush, planting trees), as the Terrain card does."""
        if name not in ("terrain", "trees"):
            raise RemoteError("tool is terrain or trees")
        self.window.inspector.tool_wanted.emit(name, dict(values))

    @command
    def brush_shapes(self):
        """[[shape, picture file]]: white is full strength."""
        ICONS.mkdir(parents=True, exist_ok=True)
        result = []
        for shape in terrain.SHAPES:
            path = ICONS / f"{shape}.png"
            if not path.exists():
                shape_icon(shape, 48).pixmap(48, 48).toImage().convertToFormat(QImage.Format.Format_ARGB32).save(str(path))
            result.append([shape, str(path)])
        return result

    @edit
    def terrain_layer(self, id, what, number=0):
        """Add a paint layer at the end, or remove layer number (from 1); its paint goes to the first remaining one."""
        values = self._terrain(id)
        if what == "add":
            new = terrain_layers.added(values)
        elif what == "remove":
            new = terrain_layers.removed(values, int(number))
        else:
            raise RemoteError("what is add or remove")
        self.doc.patch("inspector.terrain_layer", "scene", id, ("components", "Terrain"), new)

    @edit
    def terrain_flatten(self, id, height):
        """The whole ground at one height, like Flatten Tile in Unity."""
        values = self._terrain(id)
        side = terrain.side_of(values)
        self.doc.patch("terrain.flatten_all", "scene", id, ("components", "Terrain", "Heights"), terrain.encoded(np.full((side, side), float(height), "<f4")))

    @command
    def terrain_heightmap(self, id, what):
        """Import or export the heightmap through a file dialog, like Import Raw / Export Raw in Unity."""
        self._terrain(id)
        if what not in heightmap_files.ACTIONS:
            raise RemoteError(f"what is one of {list(heightmap_files.ACTIONS)}")
        heightmap_files.ACTIONS[what](self.window.inspector, self.doc, [id])
