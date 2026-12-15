"""Правки открытого контроллера по просьбе окна «Аниматор» (оно на C#). Каждая — новая запись контроллера в документе,
поэтому Ctrl+Z её отменяет. Сами правила (что такое слой, группа, стрелка) — core/anim/controller.py и controller_groups.py."""
from ..core.anim import controller as ctl, controller_groups as groups
from ..kit import tr

# какие поля окно может менять у состояния, группы и перехода
FIELDS = {
    "state": ("name", "speed", "speedParameter", "tree", "blend", "blendY", "motions", "behaviours"),
    "group": ("name", "behaviours"),
    "transition": ("conditions", "exitTime", "duration", "fixed", "offset", "toSelf"),
}


class AnimatorEdits:
    def __init__(self, link):
        self.link = link

    @property
    def layer(self):
        return self.link.layer_data

    @property
    def controller(self):
        return self.link.controller

    # --- поле графа ------------------------------------------------------------------------------------
    def move(self, places):
        """Плашки перетащили: {id: (x, y)} — одной отменой."""
        layer = self.layer
        for key, (x, y) in places.items():
            if key in layer["states"] or key in layer["groups"]:
                layer = groups.move(layer, key, x=x, y=y)
        self.link.write_layer(layer)

    def add_state(self, x, y, clip=""):
        """Новое состояние в открытой группе; с клипом — сразу с ним и его именем. Возвращает id."""
        clip_name = clip.rsplit("/", 1)[-1].rsplit("#", 1)[-1].rsplit(".", 1)[0]
        name = clip_name if clip else str(tr("animator.state"))
        new = {**ctl.state(name, x, y, clip), "group": self.link.group}
        layer, i = ctl.add_state(self.layer, new)
        self.link.write_layer(layer)
        return i

    def add_group(self, x, y):
        """Новая группа состояний внутри открытой. Возвращает id."""
        new = groups.group(str(tr("animator.group")), x, y, self.link.group)
        layer, i = groups.add(self.layer, new)
        self.link.write_layer(layer)
        return i

    def connect(self, start, end):
        """Стрелка между плашками. Возвращает id перехода или "" — так вести нельзя (в Entry, из Entry в Exit, в себя)."""
        layer = self.layer
        begin = groups.ENTRY + self.link.group if start == groups.ENTRY else start
        allowed = end not in (start, groups.ENTRY, groups.UP) and groups.known(layer, {"from": begin, "to": end})
        if not allowed:
            return ""
        layer, i = ctl.connect(layer, begin, end)
        self.link.write_layer(layer)
        return i

    def set_default(self, key):
        """С этого состояния (или группы) начинает открытая группа."""
        self.link.write_layer(groups.set_default(self.layer, self.link.group, key))

    def gather(self, keys):
        """Сложить состояния и группы в новую группу. Возвращает её id."""
        layer, i = groups.gather(self.layer, keys, self.link.group, str(tr("animator.group")))
        self.link.write_layer(layer)
        return i

    def dissolve(self, key):
        """Разобрать группу: всё, что внутри, — наружу."""
        self.link.write_layer(groups.dissolve(self.layer, key))

    def remove(self, keys, transitions):
        """Убрать состояния и группы keys и переходы transitions — одной отменой."""
        layer = self.layer
        for i in transitions:
            layer = ctl.remove_transition(layer, i)
        for key in keys:
            if key in layer["groups"]:
                layer = groups.remove(layer, key)
            elif key in layer["states"]:
                layer = ctl.remove_state(layer, key)
        self.link.write_layer(layer)

    # --- свойства выбранного -----------------------------------------------------------------------------
    def change(self, kind, i, values, merge=None):
        """Поменять поля состояния, группы или перехода. merge — метка: ползунок тянут — одна отмена."""
        values = {name: value for name, value in values.items() if name in FIELDS[kind]}
        if "name" in values and not str(values["name"]).strip():
            del values["name"]                      # пустое имя не берём
        layer = self.layer
        if kind == "state":
            layer = ctl.set_state(layer, i, **values)
        elif kind == "group":
            layer = groups.change(layer, i, **values)
        else:
            layer = ctl.set_transition(layer, i, **values)
        self.link.write_layer(layer, merge)

    # --- параметры ---------------------------------------------------------------------------------------
    def add_parameter(self, kind):
        self.link.write(ctl.add_parameter(self.controller, kind))

    def rename_parameter(self, old, new):
        """Вместе со всеми условиями и Blend Tree, где он встречается. Занятое или пустое имя — ничего не меняется."""
        self.link.write(ctl.rename_parameter(self.controller, old, new.strip()))

    def remove_parameter(self, name):
        self.link.write(ctl.remove_parameter(self.controller, name))

    def set_parameter(self, name, value, merge=None):
        """Значение параметра по умолчанию."""
        controller = self.controller
        parameters = [{**p, "default": value} if p["name"] == name else p for p in controller["parameters"]]
        self.link.write({**controller, "parameters": parameters}, merge)

    # --- слои --------------------------------------------------------------------------------------------
    def add_layer(self):
        controller = self.controller
        new = ctl.layer(f"Layer {len(controller['layers'])}")
        self.link.write({**controller, "layers": [*controller["layers"], new]})

    def remove_layer(self, number):
        """Основной слой (первый) есть всегда."""
        controller = self.controller
        if number > 0:
            self.link.write({**controller, "layers": [one for n, one in enumerate(controller["layers"]) if n != number]})

    def change_layer(self, number, values, merge=None):
        """Вес слоя или его маска (список костей; None — двигает все)."""
        controller = self.controller
        new = {**controller["layers"][number], **values}
        self.link.write(ctl.with_layer(controller, number, new), merge)
