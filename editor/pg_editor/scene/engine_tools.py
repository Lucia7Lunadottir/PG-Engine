"""Ручки инструментов, которые рисует и считает движок (её решение 16.12: всё поверх «Сцены» — движком, как Handles в Unity).

Здесь — сторона редактора: какой инструмент и у какого объекта (scene_tool), мышь движку (tool_mouse), а в ответ — что
взяли (tool_grab) и на сколько сдвинуть (tool_shift). Сдвиг записывает в сцену редактор: так работает Ctrl+Z.
Сама геометрия ручек и счёт — engine/src/PG.EditorHost/SceneTools. Сообщения — docs/PROTOCOL.md."""
import itertools

from PyQt6.QtGui import QVector3D

from ..core import transforms as tf

_gesture = itertools.count(1)


class EngineMove:
    """«Двигать» у объектов силами движка. tool — инструмент редактора (scene/tools/handles.py, MoveTool): от него —
    что выделено и выбор рамкой мимо ручек."""

    def __init__(self, tool):
        self.tool = tool
        self.waiting = False            # нажали, движок ещё не ответил, что взяли
        self.pressed = None             # где нажали
        self.held = None                # последнее движение, пока ждали ответа
        self.gesture = None             # номер жеста движка, пока тянем
        self.before = {}
        self.merge = None

    @property
    def ctx(self):
        return self.tool.ctx

    def active(self):
        """Работает ли путь движка: он рисует «Сцену», и это объект, а не кость или конец Tween."""
        return self.ctx.engine is not None and self.ctx.live() and self.tool._bone() is None

    def state(self):
        """Что сказать движку о ручках (scene_tool)."""
        ids = self.tool.ids()
        snap = self.ctx.snap
        return {"tool": "move" if ids else "", "anchor": ids[-1] if ids else "", "space": self.ctx.space_name,
                "snap": snap.enabled, "held": snap.held, "step": snap.step, "shown": self.ctx.gizmos.shows("handles")}

    def _mouse(self, kind, pos):
        self.ctx.engine.send(type="tool_mouse", kind=kind, x=pos.x(), y=pos.y())

    def press(self, pos, additive):
        """Нажали: выбор рамкой начинается сразу, а движок скажет, не на ручку ли нажали."""
        self.tool.selector.press(pos, additive)
        self.waiting, self.pressed, self.held, self.gesture = True, pos, None, None
        self._mouse("down", pos)

    def grabbed(self, message):
        """Движок ответил, что взяли. «» — мимо ручек: выбор продолжается; free — крестик в середине: тянет редактор
        (привязки к поверхностям пока здесь); ось или плоскость — тянет движок."""
        if not self.waiting:
            return                                      # мышь уже отпустили: поздний ответ ничего не начинает
        self.waiting = False
        name = message.get("handle", "")
        if not name:
            if self.held is not None:
                self.tool.selector.move(self.held)
            return
        self.tool.selector.cancel()
        if name == "free":
            return self.tool.grab_free(self.pressed, self.held)
        self.gesture = message.get("gesture")
        self.before = {i: self.ctx.scene[i] for i in self.tool.ids()}
        self.merge = ("move", next(_gesture))
        if self.held is not None:
            self._mouse("move", self.held)

    def move(self, pos):
        if self.waiting:
            self.held = pos                             # движок ещё думает: решим, кому отдать, когда ответит
        elif self.gesture is not None:
            self._mouse("move", pos)
        elif self.tool.drag is not None:
            self.tool.drag_free(pos)
        else:
            self.tool.selector.move(pos)

    def shifted(self, message):
        """Движок посчитал сдвиг: записать в сцену одной правкой на весь жест."""
        if self.gesture is None or message.get("gesture") != self.gesture:
            return
        shift = QVector3D(*message["shift"])
        scene = self.ctx.scene
        changes = {i: tf.moved(scene, item, shift) for i, item in self.before.items() if i in scene}
        self.ctx.doc.edit("edit.move", "scene", {i: v for i, v in changes.items() if v}, self.merge)

    def release(self, pos):
        was_waiting = self.waiting
        self.waiting = False
        self._mouse("up", pos)
        if self.gesture is not None or self.tool.drag is not None:
            self.gesture = None
            self.tool.drag = None
            return
        if was_waiting and self.held is not None:
            self.tool.selector.move(self.held)
        self.tool.selector.release(pos)

    def cancel(self):
        self.waiting = False
        self.gesture = None
        if self.ctx.engine is not None:
            self.ctx.engine.send(type="tool_mouse", kind="up", x=0, y=0)


IDLE = {"tool": "", "anchor": "", "space": "global", "snap": False, "held": False, "step": .5, "shown": False}


def tell_tool(viewport):
    """Сказать движку, чьи ручки рисовать: у «Двигать» с объектами — его, у остальных инструментов — ничьи.
    Поменялось — нужен новый кадр (версия сцены растёт)."""
    moving = getattr(viewport.tool, "engine", None)
    state = moving.state() if moving is not None and moving.active() else dict(IDLE)
    state["scale"] = viewport.devicePixelRatioF()
    if state != viewport.told_tool:
        viewport.told_tool = state
        viewport.engine.send(type="scene_tool", **state)
        viewport.version += 1
