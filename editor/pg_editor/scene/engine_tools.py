"""Ручки инструментов, которые рисует и считает движок (её решение 16.12: всё поверх «Сцены» — движком, как Handles в Unity).

Здесь — сторона редактора, общая для всех таких инструментов («Двигать», «Повернуть», «Растянуть»): какой инструмент и у
какого объекта (scene_tool), мышь движку (tool_mouse), а в ответ — что взяли (tool_grab) и что сделать (tool_change).
Записывает в сцену редактор — так работает Ctrl+Z; как именно — решает инструмент (from_engine).
Сами ручки и счёт — engine/src/PG.EditorHost/SceneTools. Сообщения — docs/PROTOCOL.md."""
import itertools

_gesture = itertools.count(1)

IDLE = {"tool": "", "anchor": "", "space": "global", "snap": False, "held": False, "step": .5, "angle": 15.0, "scale_step": .1, "shown": False}


class EngineHandles:
    """Путь движка у одного инструмента редактора. tool — сам инструмент (scene/tools): от него — что выделено, выбор
    рамкой мимо ручек и как записать то, что посчитал движок."""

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
        return {"tool": self.tool.name if ids else "", "anchor": ids[-1] if ids else "", "space": self.ctx.space_name,
                "snap": snap.enabled, "held": snap.held, "step": snap.step, "angle": snap.angle, "scale_step": snap.scale,
                "shown": self.ctx.gizmos.shows("handles")}

    def _mouse(self, kind, pos):
        self.ctx.engine.send(type="tool_mouse", kind=kind, x=pos.x(), y=pos.y())

    def press(self, pos, additive):
        """Нажали: выбор рамкой начинается сразу, а движок скажет, не на ручку ли нажали."""
        self.tool.selector.press(pos, additive)
        self.waiting, self.pressed, self.held, self.gesture = True, pos, None, None
        self._mouse("down", pos)

    def grabbed(self, message):
        """Движок ответил, что взяли. «» — мимо ручек: выбор продолжается; free — крестик «Двигать»: тянет редактор
        (привязки к поверхностям пока здесь); остальное тянет движок."""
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
        self.before = {entity_id: self.ctx.scene[entity_id] for entity_id in self.tool.ids()}
        self.merge = (self.tool.name, next(_gesture))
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

    def changed(self, message):
        """Движок посчитал, что сделать: записать в сцену одной правкой на весь жест."""
        if self.gesture is None or message.get("gesture") != self.gesture or message.get("tool") != self.tool.name:
            return
        scene = self.ctx.scene
        change = message["change"]
        changes = {key: self.tool.from_engine(scene, item, change) for key, item in self.before.items() if key in scene}
        self.ctx.doc.edit("edit.move", "scene", {change_key: change for change_key, change in changes.items() if change}, self.merge)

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


class EngineDriven:
    """Примесь к инструменту с ручками: у объектов, пока движок рисует «Сцену», — путь движка (EngineHandles);
    у костей, конца Tween и без движка — прежний, в самом инструменте. Инструмент пишет from_engine: как записать
    то, что посчитал движок."""

    def __init__(self, context):
        super().__init__(context)
        self.engine = EngineHandles(self)

    def press(self, pos, additive):
        if self.engine.active():
            return self.engine.press(pos, additive)
        super().press(pos, additive)

    def move(self, pos):
        if self.engine.active():
            return self.engine.move(pos)
        super().move(pos)

    def release(self, pos):
        if self.engine.active():
            return self.engine.release(pos)
        super().release(pos)

    def cancel(self):
        self.engine.cancel()
        super().cancel()

    def paint(self, painter):
        """Ручки у объектов рисует движок; здесь — только рамка выбора."""
        if self.engine.active():
            return self.selector.paint(painter)
        super().paint(painter)

    def from_engine(self, scene, item, change):
        """Запись объекта после того, что посчитал движок. Пишет инструмент."""
        raise NotImplementedError


def tell_tool(viewport):
    """Сказать движку, чьи ручки рисовать: у инструментов с путём движка — их, у остальных — ничьи.
    Поменялось — нужен новый кадр (версия сцены растёт)."""
    if not viewport.engine.alive:
        return                                      # не запомнили — скажем, когда движок запустится
    handles = getattr(viewport.tool, "engine", None)         # ручки (EngineHandles) или кисть (engine_brush.EngineBrush)
    state = handles.state() if handles is not None and handles.active() else dict(IDLE)
    state["scale"] = viewport.devicePixelRatioF()
    if state != viewport.told_tool:
        viewport.told_tool = state
        viewport.engine.send(type="scene_tool", **state)
        viewport.version += 1


def _band(tool):
    """Рамка выбора, которую сейчас тянут: [x0, y0, x1, y1] в точках окна; None — не тянут."""
    from .tools.select import SelectTool
    selector = tool if isinstance(tool, SelectTool) else getattr(tool, "selector", None)
    if selector is None or selector.start is None or selector.now is None:
        return None
    return [selector.start.x(), selector.start.y(), selector.now.x(), selector.now.y()]


def engine_paints(viewport):
    """Рисует ли движок то, что рисует инструмент: рамку выбора и ручки (у «Выбрать» и у инструментов с путём движка)."""
    from .tools.base import Tool
    from .tools.select import SelectTool
    if not viewport.context.live():
        return False
    handles = getattr(viewport.tool, "engine", None)
    if isinstance(viewport.tool, SelectTool) or (handles is not None and handles.active()):
        return True
    return type(viewport.tool).paint is Tool.paint          # инструмент рисует только свои фигуры — их рисует движок


def tell_marks(viewport):
    """Сказать движку, что ещё показать поверх «Сцены»: рамку выбора, имя выделенного, кубик осей, подсказку, значки
    света и камер, зоны, звук, толпу, рельсы и сплайны (kinds — включённые галочки «Гизмо») — и цвета темы. Поменялось — нужен новый кадр."""
    from ..kit import qt, tr
    if not viewport.engine.alive:
        return                                      # не запомнили — скажем, когда движок запустится
    gizmos = viewport.gizmos
    scene = viewport.doc.data["scene"]
    chosen = [entity_id for entity_id in viewport.doc.selection["scene"] if entity_id in scene]
    names = gizmos.shows("names") and bool(chosen) and not scene[chosen[-1]]["folder"]
    hint = f"{tr(f'tool.{viewport.tool.name}.hint')}\n{tr('viewport.hint')}" if gizmos.shows("hints") else ""
    state = {"chosen": chosen, "band": _band(viewport.tool) if engine_paints(viewport) else None, "names": names,
             "axes": gizmos.shows("axes"), "lights": gizmos.shows("lights"), "cameras": gizmos.shows("cameras"), "hint": str(hint),
             "kinds": [kind for kind in ("zones", "sounds", "crowds", "splines", "cameras") if gizmos.shows(kind)],
             "accent": qt.theme_color("accent").name(), "back": qt.theme_color("crust").name(), "text": qt.theme_color("text").name()}
    if state != viewport.told_marks:
        viewport.told_marks = state
        viewport.engine.send(type="scene_marks", **state)
        viewport.version += 1


def forget_told(viewport):
    """Движок (пере)запустился: он ничего не знает об инструменте и пометках — сказать заново со следующим кадром."""
    viewport.told_tool = viewport.told_marks = viewport.told_shapes = None


def tell_shapes(viewport):
    """Сказать движку фигуры в мире: круг кисти, линейку, зону, которую тянут, кости выделенной модели (scene/shapes.py).
    Поменялись — нужен новый кадр."""
    from .shapes import Shapes
    if not viewport.engine.alive:
        return
    out = Shapes()
    if viewport.context.live():
        viewport.tool.shapes(out)
        skeleton = viewport.context.skeleton
        if skeleton is not None and skeleton.shown_for(viewport.doc.selection["scene"]):
            skeleton.shapes(out)
    state = out.message()
    if state != viewport.told_shapes:
        viewport.told_shapes = state
        viewport.engine.send(type="scene_shapes", **state)
        viewport.version += 1
