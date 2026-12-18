"""Своя панель редактора: файл .pgpanel (XML, как UXML). Здесь только чтение, без окон.

Файл ничего не запускает сам: команды выполняются, только когда человек нажал кнопку.
"""
from dataclasses import dataclass, field
import json
import shlex
import xml.etree.ElementTree as ElementTree

SUFFIX = ".pgpanel"
LIMIT = 1 << 20
# элемент -> (обязательные свойства, необязательные)
ELEMENTS = {"Panel": ((), ("title",)), "Row": ((), ()), "Column": ((), ()), "Foldout": (("title",), ("open",)), "Label": (("text",), ()),
            "Title": (("text",), ()), "Button": (("text", "run"), ("hint",)), "Field": (("component", "name"), ("label",)),
            "Separator": ((), ()), "Space": ((), ())}
COMMON = ("style", "class")

TEMPLATE = """<!-- Моя панель. Сохрани файл, и она сразу обновится. Подсказка: docs/PANELS.md -->
<Panel title="Моя панель">
  <Title text="Создать"/>
  <Row>
    <Button text="Куб" run="create preset=cube"/>
    <Button text="Герой" run="create preset=hero3 name=Герой"/>
  </Row>
  <Separator/>
  <Title text="Выделенный объект"/>
  <Field component="Transform" name="Position"/>
  <Field component="Light" name="Intensity"/>
  <Button text="Поставить в ноль" run="set id=$selected component=Transform field=Position value=[0,0,0]"/>
</Panel>
"""


class PanelError(ValueError):
    """Что в файле не так, по-человечески."""


@dataclass
class Node:
    kind: str
    values: dict
    children: list = field(default_factory=list)


def parse(text):
    if len(text) > LIMIT:
        raise PanelError("файл слишком большой")
    try:
        root = ElementTree.fromstring(text)
    except ElementTree.ParseError as error:
        raise PanelError(f"строка {error.position[0]}: {error}") from error
    if root.tag != "Panel":
        raise PanelError("снаружи должен быть <Panel>")
    return _node(root)


def _node(element):
    if element.tag not in ELEMENTS:
        raise PanelError(f"нет такого элемента <{element.tag}>; есть: {', '.join(ELEMENTS)}")
    needed, extra = ELEMENTS[element.tag]
    for name in needed:
        if name not in element.attrib:
            raise PanelError(f"у <{element.tag}> не хватает {name}=\"…\"")
    for name in element.attrib:
        if name not in (*needed, *extra, *COMMON):
            raise PanelError(f"у <{element.tag}> не бывает {name}")
    return Node(element.tag, dict(element.attrib), [_node(child) for child in element])


def commands(text, selected):
    """[(команда, значения)] из «create preset=cube; play». $selected — выделенный объект, $each — по разу на каждый."""
    result = []
    for line in (part.strip() for part in text.replace("\n", ";").split(";")):
        if not line:
            continue
        try:
            name, *pairs = shlex.split(line)
        except ValueError as error:
            raise PanelError(f"{line}: {error}") from error
        if "$selected" in line and not selected:
            raise PanelError("сначала выдели объект")
        for target in selected if "$each" in line else selected[-1:] or [""]:
            values = {}
            for pair in pairs:
                key, sign, value = pair.partition("=")
                if not sign:
                    raise PanelError(f"{pair}: нужно имя=значение")
                values[key] = target if value in ("$selected", "$each") else _value(value)
            result.append((name, values))
    return result


def _value(text):
    try:
        return json.loads(text)
    except ValueError:
        return text
