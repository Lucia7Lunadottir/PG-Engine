"""Кисть, которую считает движок (её решение 16.12: ядро по частям на C#): земля и лес — engine/src/PG.EditorHost/SceneTools/Brushes.
Редактор говорит, какая кисть и с какими настройками (scene_tool), шлёт мышь (tool_mouse); движок отвечает, взял ли (tool_grab:
«brush» — на земле, «» — мимо) и что записать (tool_change: строки полей Terrain). Записывает редактор — весь мазок одной отменой.
Так же, как ручки «Двигать» (engine_tools.EngineHandles), только без ручек и выбора рамкой."""
import itertools

from .engine_tools import IDLE

_stroke = itertools.count(1)


class EngineBrush:
    """Путь движка у кисти. tool — сам инструмент (scene/tools/terrain.py, trees.py); он даёт:
    chosen() — на чём рисовать, brush_settings() — свои настройки для движка, written(change) — {id: запись} из ответа движка,
    brush_allowed() — кисть ли это сейчас (у земли «Соседняя земля» — не кисть). Новая кисть — эти четыре метода у инструмента."""

    def __init__(self, tool):
        self.tool = tool
        self.gesture = None             # номер мазка у движка, пока он рисует
        self.waiting = False
        self.merge = None

    @property
    def ctx(self):
        return self.tool.ctx

    def active(self):
        """Кисть считает движок, если он рисует «Сцену»; «Соседняя земля» — не кисть, её делает редактор."""
        return self.ctx.engine is not None and self.ctx.live() and self.tool.brush_allowed()

    def state(self):
        """Что сказать движку (scene_tool): какая кисть, на какой земле (выделенной), с какими настройками."""
        return {**IDLE, "tool": self.tool.name, "anchor": self.tool.chosen(), **self.tool.brush_settings()}

    def _mouse(self, kind, pos, additive=False):
        self.ctx.engine.send(type="tool_mouse", kind=kind, x=pos.x(), y=pos.y(), additive=additive)

    def press(self, pos, additive):
        self.waiting, self.gesture = True, None
        self._mouse("down", pos, additive)

    def grabbed(self, message):
        if not self.waiting:
            return
        self.waiting = False
        if message.get("handle") == "brush":
            self.gesture = message.get("gesture")
            self.merge = (self.tool.name, next(_stroke))

    def move(self, pos):
        if self.gesture is not None or self.waiting:
            self._mouse("move", pos)

    def changed(self, message):
        """Движок посчитал мазок: что записать (инструмент знает, во что) — одной правкой на весь мазок."""
        if self.gesture is None or message.get("gesture") != self.gesture or message.get("tool") != self.tool.name:
            return
        items = self.tool.written(message["change"])
        if items:
            if not self.ctx.doc.selection["scene"] or not set(self.ctx.doc.selection["scene"]) & set(items):
                self.ctx.doc.select("scene", [next(iter(items))])
            self.ctx.doc.edit(f"tool.{self.tool.name}", "scene", items, self.merge)

    def release(self, pos):
        """Отпустили. Ответы движка на этот мазок (взял, части мазка) могут прийти и после: движок отвечает по порядку,
        поэтому мазок не забываем — его закроет следующее нажатие. Иначе быстрая короткая черта терялась бы."""
        self._mouse("up", pos)

    def cancel(self):
        self.waiting, self.gesture = False, None
        if self.ctx.engine is not None:
            self.ctx.engine.send(type="tool_mouse", kind="up", x=0, y=0)


def spliced(old, part):
    """Строка поля Terrain с присланными полосами: движок шлёт только изменившиеся полосы ({"count", "bands": {номер: полоса}}),
    а не всю строку (её 16.12: на большой земле целые строки по ~6 МБ на каждое движение — зависание и рост памяти).
    Старая строка не полосами или другого размера — движок прислал все полосы."""
    count = part["count"]
    bands = old[2:].split(",") if old.startswith("2:") and old.count(",") == count - 1 else [""] * count
    for band_key, band in part["bands"].items():
        bands[int(band_key)] = band
    return "2:" + ",".join(bands)

