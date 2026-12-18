"""Связывает окно «Управление» (оно на C#: engine/src/PG.Editor/InputActions) с редактором: какой набор действий открыт,
что выбрано (действие, его назначение или часть составного) — и правки. Действия лежат в документе (раздел «input»):
правки отменяются Ctrl+Z. Что окну показать — app/input_shown.py; команды для окна — app/remote_input.py;
правки выбранного назначения и списков Interactions и Processors — app/input_binding_edits.py;
«Слушать» (нажать клавишу или кнопку вместо выбора из списка) — app/input_listen.py."""
from PyQt6 import sip
from PyQt6.QtCore import QObject, pyqtSignal

from ..core.document import new_id
from ..core.input import input_bindings
from ..core.input import input_model
from . import input_shown
from .input_binding_edits import BindingEdits
from .input_listen import InputListener
from .window_place import WindowPlace


class InputPlace(WindowPlace):
    """Место окна «Управление»: вкладка в середине редактора или страница «Настроек»."""
    section = "input"                       # Delete на этой вкладке — не объекту сцены
    shown = pyqtSignal(bool)                # место открыли или закрыли: пора слушать геймпады или перестать

    def __init__(self):
        super().__init__()
        self.view = None                    # окно на C#, когда оно встало на место

    def take(self, view):
        super().take(view)
        self.view = view

    def showEvent(self, event):
        super().showEvent(event)
        self.shown.emit(True)

    def hideEvent(self, event):
        super().hideEvent(event)
        self.shown.emit(False)


class InputLink(QObject):
    shown = pyqtSignal(bool)                # вкладку или страницу «Настроек» открыли или закрыли
    changed = pyqtSignal()                  # окну — перечитать

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.map = input_model.FIRST_MAP
        self.where = (None, None, None)     # (id действия, номер назначения или None, ключ части составного или None)
        self.pads = ""
        self.pressed = set()
        self.places = []
        self.listener = InputListener(self)
        self.bindings = BindingEdits(self)
        self.listener.picked.connect(self.bindings.set_path)
        self.listener.changed.connect(self.changed.emit)
        self.host = self.place()
        doc.changed.connect(lambda section, _ids: section == "input" and self.refresh())
        self.show_gamepads([], [])

    @property
    def items(self):
        return self.doc.data["input"]

    @property
    def current(self):
        return self.where[0]

    def place(self):
        """Ещё одно место для окна (страница «Настроек»): все места показывают одно и то же и правят один документ."""
        place = InputPlace()
        place.shown.connect(self.shown.emit)
        place.destroyed.connect(lambda: sip.isdeleted(self) or self._forget(place))
        self.places.append(place)
        return place

    def _forget(self, gone):
        """Страницу «Настроек» закрыли: её места больше нет."""
        self.places = [place for place in self.places if place is not gone]

    # --- что показано ----------------------------------------------------------------------------------
    def _shown_ids(self):
        """id действий открытого набора по порядку."""
        items = self.items
        return sorted((item for item in items if input_model.map_of(items[item]) == self.map), key=lambda item: items[item]["order"])

    def refresh(self):
        """Данные поменялись: набор и выбранное — такие, какие ещё есть."""
        items = self.items
        names = input_model.maps(items)
        action_id, number, _part = self.where
        if action_id in items:
            self.map = input_model.map_of(items[action_id])           # отменили правку — показать её набор
        elif self.map not in names:
            self.map = names[0]
        ids = self._shown_ids()
        if action_id not in ids:
            self.where = (next(iter(ids), None), None, None)
        elif number is not None and number >= len(items[action_id]["bindings"]):
            self.where = (action_id, None, None)                # назначение убрали
        self.changed.emit()

    def state(self):
        """Всё, что показывает окно: наборы, действия открытого набора, выбранное и его свойства, геймпады."""
        items = self.items
        action_id, number, part = self.where
        action = items.get(action_id)
        if action is None:
            props = None
        elif number is None:
            props = input_shown.action_props(action)
        else:
            props = input_shown.binding_props(action["bindings"][number], part, action["type"])
        return {"maps": input_model.maps(items), "map": self.map, "actions": input_shown.action_rows(items, self._shown_ids()),
                "where": [action_id or "", -1 if number is None else number, part or ""], "props": props, "pads": self.pads,
                "listening": self.listening}

    def devices(self):
        """Устройства для окна «Чем вызывать действие»: под тип выбранного действия."""
        action = self.items.get(self.current)
        return input_shown.devices(action["type"] if action else None)

    def show_gamepads(self, pads, pressed):
        """Что подключено и что на нём нажато сейчас; пока «Слушаем» — новое нажатое становится назначением."""
        names = "\n".join(f"🎮 {pad['name']} — {pad['kind']}" for pad in pads)
        buttons = ", ".join(input_shown.word(f"control.{text.replace('/', '')}") for text in pressed)
        text = (names or input_shown.word("input.no_pads")) + (f"\n\n{buttons}" if buttons else "")
        for control in set(pressed) - self.pressed:
            self.listener.hear(control)
        self.pressed = set(pressed)
        if text != self.pads:
            self.pads = text
            self.changed.emit()

    # --- выбрать ---------------------------------------------------------------------------------------
    def choose(self, action_id, binding=None, part=None):
        """Выбрать действие, его назначение (номер) или часть составного, как щелчком в дереве."""
        self.listen(False)
        self.where = (action_id, binding, part)
        self.refresh()

    def use_map(self, name):
        self.listen(False)
        self.map = name
        self.where = (None, None, None)
        self.refresh()

    # --- правки ----------------------------------------------------------------------------------------
    def edit(self, **values):
        """Поменять ключи выбранного действия; None — убрать ключ."""
        if self.current in self.items:
            action = {**self.doc.copy("input", self.current), **values}
            self.doc.edit("input.edit", "input", {self.current: {key: value for key, value in action.items() if value is not None}})

    def rename(self, name):
        """Имя станет словом в C#. True — переименовано."""
        action = self.items.get(self.current)
        if action is None or name == action["name"]:
            return False
        others = {item["name"] for item_key, item in self.items.items() if item_key != self.current}
        if not input_model.valid_name(name, others):
            return False
        self.edit(name=name)
        return True

    def set_types(self, action_type, control_type):
        """Action Type и Control Type выбранного действия."""
        new = input_bindings.with_types(self.items[self.current], action_type, control_type)
        self.edit(type=new["type"], **{"pass": new.get("pass"), "control": new.get("control")})

    def add(self, to_map=""):
        """Новое действие; набор появляется вместе с первым своим действием."""
        taken = {item["name"] for item in self.items.values()}
        number = 1
        while f"Action{number}" in taken:
            number += 1
        item_id = new_id()
        self.where = (item_id, None, None)
        self.doc.edit("input.add", "input", {item_id: {"name": f"Action{number}", "type": "Button", "map": to_map or self.map, "bindings": [],
                                                      "order": self.doc.next_order("input")}})

    def add_map(self, name):
        """Новый набор действий: появляется вместе с первым действием. False — имя не годится (оно станет словом в C#)."""
        if not input_model.valid_name(name, set(input_model.maps(self.items))):
            return False
        self.add(name)
        return True

    def rename_map(self, old, new):
        items = self.items
        if old not in input_model.maps(items) or not input_model.valid_name(new, set(input_model.maps(items))):
            return False
        self.doc.edit("input.map_rename", "input", {item: {**self.doc.copy("input", item), "map": new} for item in items if input_model.map_of(items[item]) == old})
        return True

    def remove(self):
        """Убрать выбранное действие."""
        if self.current:
            self.doc.edit("edit.delete", "input", {self.current: None})

    def remove_at(self, action_id, number=None):
        """Убрать действие или одно его назначение."""
        self.where = (action_id, number, None)
        if number is None:
            self.remove()
        else:
            self.bindings.replace(number, None)

    # --- «Слушать» ---------------------------------------------------------------------------------------
    @property
    def listening(self):
        return self.listener.on

    def listen(self, on):
        """Ждать нажатия: следующая клавиша, кнопка мыши или геймпада станет путём выбранного назначения."""
        self.listener.listen(bool(on) and self.bindings.chosen is not None)
