"""Палитра плиток: лист выбранного Tilemap, порезанный на клетки. Окно — на C# (engine/src/PG.Editor/Tiles/TilePaletteWindow.cs);
здесь — что ему показать и что делать со щелчком: щёлкнула плитку — ею рисует инструмент «Плитки» (scene/tools/tiles.py)."""
import hashlib
from pathlib import Path

from PyQt6.QtCore import QObject, QRect
from PyQt6.QtGui import QImage

from ..core import transforms
from .project_shown import THUMBS

TOOL = "tiles"
MOST = 4096                         # столько номеров плиток умеет инструмент (поле «Плитка №»)


class TilePaletteLink(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        window.scene_page.tool_used.connect(self._tool_used)

    @property
    def tool(self):
        return self.window.viewport.tools[TOOL]

    def open(self):
        """Показать окно палитры (второй раз — поднять уже открытое)."""
        self.window.extensions.windows.open_dialog("tiles")

    def _tool_used(self, name):
        if name == TOOL:
            self.open()

    def tilemap(self):
        """Поле плиток, которым рисует инструмент: выделенное, а если не выделено — первое в сцене."""
        return self.tool.chosen()

    def state(self):
        """Что показать: имя поля, картинки клеток по номерам, сколько столбцов, выбранный номер; hint — почему пусто."""
        key = self.tilemap()
        answer = {"tilemap": "", "tiles": [], "columns": 1, "tile": self.tool.values["Tile"], "hint": ""}
        if not key:
            return {**answer, "hint": "tiles.palette_no_tilemap"}
        item = self.window.doc.data["scene"][key]
        tilemap = item["components"]["Tilemap"]
        columns, rows = max(1, int(tilemap.get("Columns", 1))), max(1, int(tilemap.get("Rows", 1)))
        answer.update(tilemap=item.get("name", ""), columns=columns)
        sheet = self._sheet(tilemap.get("Tileset", ""))
        if sheet is None:
            return {**answer, "hint": "tiles.palette_no_sheet"}
        return {**answer, "tiles": cut(sheet, columns, rows)}

    def pick(self, tile):
        """Щёлкнули плитку в палитре: ею рисует инструмент; поле «Плитка №» над «Сценой» показывает тот же номер."""
        tile = max(0, min(MOST - 1, int(tile)))
        self.tool.values["Tile"] = tile
        page = self.window.scene_page
        if self.window.viewport.tool is self.tool:
            page.show_options(self.tool)
        else:
            page.use(TOOL)
        return tile

    def _sheet(self, link):
        """Файл листа на диске; None — не выбран или не найден."""
        if not link or not self.window.workspace.project:
            return None
        path = Path(self.window.workspace.project) / link
        return path if path.is_file() else None


def cut(sheet, columns, rows):
    """Клетки листа картинками (слева направо, сверху вниз — как номера плиток). Нарезка помнится по файлу, времени
    правки и делению: поправили лист — нарежется заново."""
    stamp = sheet.stat().st_mtime_ns
    folder = THUMBS / "tiles" / hashlib.sha1(f"{sheet}|{stamp}|{columns}x{rows}".encode()).hexdigest()[:24]
    names = [folder / f"{index}.png" for index in range(min(MOST, columns * rows))]
    if all(name.exists() for name in names):
        return [str(name) for name in names]
    image = QImage(str(sheet))
    if image.isNull():
        return []
    folder.mkdir(parents=True, exist_ok=True)
    width, height = image.width() // columns, image.height() // rows
    for index, name in enumerate(names):
        image.copy(QRect(index % columns * width, index // columns * height, width, height)).save(str(name))
    return [str(name) for name in names]
