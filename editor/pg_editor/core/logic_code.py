"""Граф «Логика» (Blueprint, её 10.12: «редактор графов не готов») → обычный компонент C#. Граф не исполняется
по узлам, а собирается в код, поэтому не медленнее написанного руками (docs/WWT.md, «Один редактор графов»).

Узлы описаны в data/logic_nodes.json. Белые провода (flow) — порядок действий, цветные — значения.
В шаблоне узла: $Порт — значение входа (провод или число из поля узла), %Поле — текст поля как есть.
События (OnStart, OnUpdate, OnButton) — начала цепочек; Branch и Sequence собирает сам компилятор."""
import re

from . import schema

FLOW = "flow"
INDENT = "    "


def name_of(text):
    """Имя файла → имя компонента C#: буквы, цифры, _; не с цифры."""
    clean = re.sub(r"\W", "", text) or "Logic"
    return clean if not clean[0].isdigit() else f"Logic{clean}"


def literal(kind, value):
    """Значение поля узла → текст C#."""
    if kind in ("float", "int"):
        return f"{float(value):g}f"
    if kind == "bool":
        return "true" if value else "false"
    if kind == "vec3":
        x, y, z = (float(v) for v in value)
        return f"new Vector3({x:g}f, {y:g}f, {z:g}f)"
    if kind == "color":
        return f'Color.Hex("{value}")'
    if kind == "object":
        return "self"                               # объект не указан — этот же
    return '"' + str(value).replace("\\", "\\\\").replace('"', '\\"') + '"'


class LogicCompiler:
    def __init__(self, nodes, name):
        self.name, self.problems = name_of(name), []
        self.nodes = {i: n for i, n in nodes.items() if n.get("type") != "link"}
        self.links = [n for n in nodes.values() if n.get("type") == "link"]
        self.specs = schema.LOGIC_SPECS

    # --- провода ----------------------------------------------------------------------------
    def _into(self, node, port):
        """Кто подключён ко входу: (узел, выход) или None."""
        return next(((link["from"][0], link["from"][1]) for link in self.links if link["to"] == [node, port]), None)

    def _out(self, node, port):
        """Кому идёт выход flow: список узлов."""
        return [link["to"][0] for link in self.links if link["from"] == [node, port]]

    # --- значения ---------------------------------------------------------------------------
    def value(self, node, port):
        """Выражение для входа port узла node."""
        source = self._into(node, port)
        if source and source[0] in self.nodes:
            return self.expr(source[0])
        spec, values = self.specs[self.nodes[node]["type"]], self.nodes[node].get("values", {})
        field = spec.get("fields", {}).get(port)
        if field is None and spec.get("in", {}).get(port) == "object":
            return "self"
        if field is None:
            self.problems.append(f"{self.nodes[node]['type']}.{port}: не подключено")
            return "default"
        return literal(field["kind"], values.get(port, field.get("default")))

    def expr(self, node, seen=()):
        if node in seen:
            self.problems.append(f"{self.nodes[node]['type']}: значение зависит само от себя")
            return "default"
        kind = self.nodes[node]["type"]
        return self.fill(self.specs[kind].get("expr", "default"), node, (*seen, node))

    def fill(self, template, node, seen=()):
        values = self.nodes[node].get("values", {})
        text = re.sub(r"%(\w+)", lambda m: str(values.get(m.group(1), "")), template)
        return re.sub(r"\$(\w+)", lambda m: self._port(node, m.group(1), seen), text)

    def _port(self, node, port, seen):
        source = self._into(node, port)
        if source and source[0] in self.nodes and source[0] not in seen:
            return self.expr(source[0], seen)
        return self.value(node, port)

    # --- порядок действий --------------------------------------------------------------------
    def chain(self, node, port, depth, seen=()):
        """Строки кода всего, что идёт после выхода port узла node."""
        lines = []
        for target in self._out(node, port):
            if target in seen or target not in self.nodes:
                continue
            lines += self.step(target, depth, (*seen, target))
        return lines

    def step(self, node, depth, seen):
        kind, pad = self.nodes[node]["type"], INDENT * depth
        if kind == "Branch":
            return ([f"{pad}if ({self.value(node, 'If')})", f"{pad}{{", *self.chain(node, "True", depth + 1, seen), f"{pad}}}"]
                    + ([f"{pad}else", f"{pad}{{", *else_, f"{pad}}}"] if (else_ := self.chain(node, "False", depth + 1, seen)) else []))
        if kind == "Sequence":
            return self.chain(node, "First", depth, seen) + self.chain(node, "Then", depth, seen)
        code = self.specs[kind].get("code")
        own = [f"{pad}{self.fill(code, node)}"] if code else []
        return own + self.chain(node, "Then", depth, seen)

    # --- весь компонент ----------------------------------------------------------------------
    def _events(self, event):
        return [i for i, n in self.nodes.items() if self.specs.get(n["type"], {}).get("event") == event]

    # тип переменной → (тип C#, вид поля, где в узле значение); у объекта значения нет — его выбирают в «Свойствах»
    TYPES = {"float": ("float", "float", "Float"), "bool": ("bool", "bool", "Bool"), "Vector3": ("Vector3", "vec3", "Vector"),
             "Color": ("Color", "color", "Color"), "Text": ("string", "str", "Text"), "Object": ("ObjectLink", None, None)}

    def _fields(self):
        """Переменные — поля компонента: видны в «Свойствах» объекта, туда же перетаскивают объект."""
        lines, spec = [], schema.LOGIC_SPECS["Variable"]["fields"]
        for node in [i for i, n in self.nodes.items() if self.specs.get(n["type"], {}).get("variable")]:
            v = self.nodes[node].get("values", {})
            csharp, kind, slot = self.TYPES.get(v.get("Type", "float"), self.TYPES["float"])
            name = name_of(v.get("Name", "Value"))
            if kind is None:
                lines.append(f"    public {csharp} {name};")
                continue
            value = v.get(slot, spec[slot]["default"])
            lines.append(f"    public {csharp} {name} = {literal(kind, value)};")
        return sorted(set(lines))

    def _uses_input(self):
        return any(self.specs.get(n["type"], {}).get("input") or self.specs.get(n["type"], {}).get("event") == "button" for n in self.nodes.values())

    def _body(self):
        body = []
        start = [line for node in self._events("start") for line in self.chain(node, "Do", 3)]
        if start:
            body += ["        if (!started)", "        {", "            started = true;", *start, "        }"]
        for node in self._events("update"):
            body += self.chain(node, "Do", 2)
        for node in self._events("button"):
            v = self.nodes[node].get("values", {})
            body += [f"        if (input.{name_of(v.get('Action', 'Jump'))}.{v.get('When', 'Pressed')})", "        {",
                     *self.chain(node, "Do", 3), "        }"]
        return body

    def code(self, source=""):
        """Текст файла .cs."""
        params = "ObjectLink self, ref Transform transform, in Time time" + (", in GameInput input" if self._uses_input() else "")
        return "\n".join([
            f"// Собрано из графа «Логика» {source} — правь граф, а не этот файл: он пишется заново при сохранении.",
            "using System;",
            "using System.Numerics;",
            "using PG;",
            "",
            f"public partial struct {self.name} : IComponent",
            "{",
            *self._fields(),
            "    private bool started;",
            "",
            f"    void Update({params})",
            "    {",
            *self._body(),
            "    }",
            "}",
            "",
        ])
