"""Правки назначений в окне «Управление»: добавить, заменить, сменить путь, часть или вид составного — и списки Interactions
и Processors. Что выбрано и сам документ — у связки окна (app/input_link.py); правила назначений — core/input/input_bindings.py."""
from ..core.input import input_bindings


class BindingEdits:
    def __init__(self, link):
        """link — связка окна (InputLink): у неё документ и выбранное (действие, номер назначения, часть)."""
        self.link = link

    @property
    def chosen(self):
        """Выбранное назначение или None."""
        action_id, number, _part = self.link.where
        action = self.link.items.get(action_id)
        return action["bindings"][number] if action and number is not None and number < len(action["bindings"]) else None

    def add(self, action_id, kind=input_bindings.PLAIN):
        """Новое назначение сразу выделено: его путь видно в свойствах."""
        link = self.link
        bindings = link.doc.copy("input", action_id)["bindings"]
        first_part = None if kind == input_bindings.PLAIN else input_bindings.parts(input_bindings.NEW[kind])[0][0]
        link.where = (action_id, len(bindings), first_part)
        link.doc.edit("input.edit", "input", {action_id: {**link.doc.copy("input", action_id), "bindings": bindings + [dict(input_bindings.NEW[kind])]}})

    def replace(self, number, value):
        """Заменить назначение номер number у выбранного действия; None — убрать его."""
        link = self.link
        bindings = link.doc.copy("input", link.current)["bindings"]
        if value is None:
            link.where = (link.current, None, None)     # номера сдвинулись
        bindings[number:number + 1] = [value] if value else []
        link.edit(bindings=bindings)

    def change(self, **values):
        """Поменять ключи выбранного назначения; пустой список обработчиков в файл не идёт."""
        if self.chosen is not None:
            self.replace(self.link.where[1], {key: value for key, value in {**self.chosen, **values}.items() if value != []})

    def set_path(self, path):
        """Чем вызывать: путь выбранного назначения или выбранной части составного."""
        self.link.listen(False)
        if self.chosen is not None:
            self.replace(self.link.where[1], input_bindings.set_part(self.chosen, self.link.where[2] or "path", path))

    def swap_part(self, other):
        """Сменить часть составного: пути двух частей меняются местами."""
        binding, part = self.chosen, self.link.where[2]
        if binding is not None and part and other in dict(input_bindings.parts(binding)):
            self.replace(self.link.where[1], {**binding, part: binding.get(other, ""), other: binding.get(part, "")})

    def convert(self, kind):
        """Сменить вид составного назначения (четыре кнопки, ось, с модификатором)."""
        if self.chosen is not None:
            self.replace(self.link.where[1], input_bindings.convert(self.chosen, kind))

    # --- списки Interactions и Processors ----------------------------------------------------------------
    def _stack(self, name):
        """(список сейчас, таблица видов, кому записать): interactions — у действия; processors — у назначения, если выбрано оно."""
        table = input_bindings.INTERACTIONS if name == "interactions" else input_bindings.PROCESSORS
        if name == "processors" and self.chosen is not None:
            return list(self.chosen.get("processors", [])), table, lambda items: self.change(processors=items)
        action = self.link.items.get(self.link.current) or {}
        return list(action.get(name, [])), table, lambda items: self.link.edit(**{name: items or None})

    def stack_add(self, name, kind):
        items, table, write = self._stack(name)
        write(input_bindings.added(items, kind, table))

    def stack_remove(self, name, index):
        items, _table, write = self._stack(name)
        write(input_bindings.removed(items, index))

    def stack_move(self, name, index, step):
        items, _table, write = self._stack(name)
        write(input_bindings.moved(items, index, step))

    def stack_change(self, name, index, key, value):
        items, _table, write = self._stack(name)
        write(input_bindings.changed(items, index, key, value))
