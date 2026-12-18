"""«Редактор спрайтов»: картинку режут на спрайты сеткой или по прозрачности, спрайтам дают имя и опору. Окно — на C#
(engine/src/PG.Editor/Sprites/SpriteEditorWindow.cs); здесь — что ему показать и запись нарезки в настройки картинки
(раздел документа textures → паспорт .meta при сохранении, движок получает её сразу и перерисовывает спрайты)."""
from pathlib import Path

from PyQt6.QtCore import QObject
from PyQt6.QtGui import QImageReader

from ..core import presets
from ..core.assets import sprite_slicing

SECTION = "textures"


class SpriteEditorLink(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.picture = ""                   # картинка, которую режут: путь от папки проекта

    @property
    def doc(self):
        return self.window.doc

    @property
    def project(self):
        return self.window.workspace.project

    def open(self, picture):
        """Открыть окно для картинки (второй раз — поднять уже открытое, уже с этой картинкой)."""
        if not self.project:
            return self.window.workspace.explain("assets.no_project")
        self.picture = self._opened(picture)
        self.window.extensions.windows.open_dialog("sprites")
        self.window.extensions.note_changed()
        return self.picture

    def _opened(self, picture):
        """Настройки картинки открыты в документе: в них и пишется нарезка."""
        return self.window.assets.files.open_texture(self.doc, Path(self.project) / picture)

    def size(self):
        reader = QImageReader(str(Path(self.project) / self.picture)) if self.project and self.picture else None
        found = reader.size() if reader else None
        return (found.width(), found.height()) if found and found.isValid() else (0, 0)

    def sprites(self):
        return list(self.doc.data[SECTION].get(self.picture, {}).get("Sprites") or [])

    def state(self):
        """Что показать: картинка, её размер в пикселях, вырезанные спрайты. Пусто — картинку не выбрали."""
        width, height = self.size()
        return {"picture": self.picture, "width": width, "height": height, "sprites": self.sprites(), "pivots": list(sprite_slicing.PIVOTS)}

    def _write(self, text, sprites):
        if not self.picture or self.picture not in self.doc.data[SECTION]:
            return []
        self.doc.patch(text, SECTION, self.picture, ["Sprites"], sprites)
        return sprites

    def _stem(self):
        return Path(self.picture).stem

    def slice_grid(self, columns, rows):
        """Сетка columns × rows; спрайты получают имена «картинка_номер»."""
        width, height = self.size()
        return self._write("sprites.slice", sprite_slicing.grid(self._stem(), width, height, columns, rows))

    def slice_cell_size(self, width, height):
        """Сетка по размеру клетки в пикселях."""
        whole_width, whole_height = self.size()
        return self._write("sprites.slice", sprite_slicing.by_cell_size(self._stem(), whole_width, whole_height, width, height))

    def slice_by_transparency(self):
        """Каждая фигура на прозрачном фоне — свой спрайт."""
        alpha = sprite_slicing.alpha_of(Path(self.project) / self.picture) if self.project and self.picture else None
        return self._write("sprites.slice", [] if alpha is None else sprite_slicing.by_transparency(self._stem(), alpha))

    def rename(self, name, new_name):
        """Новое имя спрайта; занятое или пустое — не меняется. Спрайты сцены с этим Slice берут новое имя."""
        sprites = self.sprites()
        new_name = new_name.strip()
        if not new_name or any(sprite["Name"] == new_name for sprite in sprites):
            return False
        self._write("sprites.rename_edit", [{**sprite, "Name": new_name} if sprite["Name"] == name else sprite for sprite in sprites])
        changes = {}
        for key, item in self.doc.data["scene"].items():
            sprite = item["components"].get("SpriteRenderer")
            if sprite and sprite.get("Sprite") == self.picture and sprite.get("Slice") == name:
                copy = self.doc.copy("scene", key)
                copy["components"]["SpriteRenderer"]["Slice"] = new_name
                changes[key] = copy
        if changes:
            self.doc.edit("sprites.rename_edit", "scene", changes)
        return True

    def set_pivot(self, name, pivot):
        """Опора спрайта: имя из sprite_slicing.PIVOTS («Center», «Bottom»…)."""
        point = list(sprite_slicing.PIVOTS.get(pivot, (.5, .5)))
        return self._write("sprites.pivot_edit", [{**sprite, "Pivot": point} if sprite["Name"] == name else sprite for sprite in self.sprites()])

    def clear(self):
        return self._write("sprites.clear_edit", [])

    def create(self, name):
        """Спрайт в сцену: объект с SpriteRenderer, который показывает этот кусок картинки."""
        if not any(sprite["Name"] == name for sprite in self.sprites()):
            return ""
        item = presets.make(self.doc, "sprite")
        item["name"] = name
        item["components"]["SpriteRenderer"].update(Sprite=self.picture, Slice=name)
        return presets.add(self.doc, item)

