"""Граф «Логика» (Blueprint, её 10.12: «редактор графов не готов») → обычный компонент C#. Граф не исполняется
по узлам, а собирается в код, поэтому не медленнее написанного руками (docs/WWT.md, «Один редактор графов»).

Узлы описаны в data/logic_nodes.json. Белые провода (flow) — порядок действий, цветные — значения.
В шаблоне узла: $Порт — значение входа (провод или число из поля узла), %Поле — текст поля как есть.
У узла с несколькими выходами-значениями (касание: Other, Point) — свой текст на каждый выход: "outs".
Здесь — значения и порядок действий; из чего состоит весь компонент — logic_component.py."""
import re

from . import logic_ports, schema

FLOW = "flow"
# циклы: заголовок; While с предохранителем — бесконечный цикл не повесит игру
LOOPS = {"ForEach": "int index_@ = 0; foreach (var item_@ in $Array)",
         "ForLoop": "for (int i_@ = (int)$First; i_@ <= (int)$Last; i_@++)",
         "While": "for (int guard_@ = 0; guard_@ < 100000 && ($If); guard_@++)"}
INDENT = "    "


def name_of(text):
    """Имя файла → имя компонента C#: буквы, цифры, _; не с цифры."""
    clean = re.sub(r"\W", "", text) or "Logic"
    return clean if not clean[0].isdigit() else f"Logic{clean}"


def safe(node):
    """Номер узла — в имя переменной C#."""
    return re.sub(r"\W", "_", str(node))


def later_name(node):
    """Метод, в который собирается то, что после Delay (движок зовёт его через CallLater)."""
    return "PgLater_" + re.sub(r"\W", "_", str(node))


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


class LogicGraph:
    """Граф и то, как из его узлов получаются выражения и строки кода."""

    def __init__(self, nodes):
        self.problems = []
        self.nodes = {i: n for i, n in nodes.items() if n.get("type") != "link"}
        self.links = [n for n in nodes.values() if n.get("type") == "link"]
        self.specs = schema.LOGIC_SPECS
        self.owner, self.later = "Logic", []          # имя компонента; узлы Delay — их продолжения станут методами
        self.traced = []                              # узлы с галочкой «сработал» (LogicTrace: подсветка в редакторе)
        self.returning = False                        # сейчас собирается метод с результатом: Return отдаёт значение

    def hit(self, node, pad):
        """Строка «узел сработал»: одна запись в массив, в кадре почти ничего не стоит."""
        if node not in self.traced:
            self.traced.append(node)
        k = self.traced.index(node)                   # писать, только если ещё нет: много потоков, одна строка кэша
        stop = f"if (PgBreak[{k}]) LogicTrace.Stop(PgGraph, \"{node}\"{''.join(', ' + p for p in self._watch(node))});"     # точка остановки (пункт 4)
        return f"{pad}if (!PgTrace[{k}]) PgTrace[{k}] = true; {stop} // @{node}"      # метка: ошибка C# в этом месте — к узлу (logic_errors)

    def _watch(self, node):
        """Что показать при остановке на узле: имя входа и его значение — у подключённых и у входов с полем."""
        pairs = []
        for port, kind in self.ports(node)[0].items():
            if kind != "flow" and (self.into(node, port) or port in self.spec(node).get("fields", {})):
                pairs += [f'"{port}"', f"(object)({self.input(node, port)})"]
        return pairs

    def kind(self, node):
        return self.nodes[node]["type"]

    def spec(self, node):
        return self.specs.get(self.kind(node), {})

    def ports(self, node):
        """(входы, выходы) — у метода и вызова зависят от параметров (core/logic_ports.py)."""
        return logic_ports.ports("logic", self.nodes[node], self.nodes)

    # --- провода ----------------------------------------------------------------------------
    def into(self, node, port):
        """Кто подключён ко входу: (узел, выход) или None."""
        return next(((link["from"][0], link["from"][1]) for link in self.links if link["to"] == [node, port] and link["from"][0] in self.nodes), None)

    def out(self, node, port):
        """Кому идёт выход flow."""
        return [link["to"][0] for link in self.links if link["from"] == [node, port] and link["to"][0] in self.nodes]

    # --- значения ---------------------------------------------------------------------------
    def expr(self, node, port="", seen=()):
        """Выражение выхода port узла node."""
        if node in seen:
            self.problems.append(f"{self.kind(node)}: значение зависит само от себя")
            return "default"
        spec = self.spec(node)
        if self.kind(node) == "Method" and port != "Do":
            return f"arg_{name_of(port)}"               # параметр своего метода
        if self.kind(node) == "Call" and port == "Result":
            return f"result_{safe(node)}"               # что вернул вызов (var перед вызовом, LogicGraph._call)
        template = spec.get("outs", {}).get(port) or spec.get("expr", "default")
        return self.fill(template, node, (*seen, node))

    def fill(self, template, node, seen=()):
        values = self.nodes[node].get("values", {})
        template = template.replace("@", re.sub(r"\W", "_", str(node)))        # @ — свой у каждого узла (переменная цикла)
        text = re.sub(r"%(\w+)", lambda m: str(values.get(m.group(1), "")), template)
        return re.sub(r"\$(\w+)", lambda m: self.input(node, m.group(1), seen), text)

    def input(self, node, port, seen=()):
        """Значение входа: по проводу или из поля узла; объект во вход-место — его место (.Position)."""
        source, spec = self.into(node, port), self.spec(node)
        wanted = self.ports(node)[0].get(port)
        if source:
            text = self.expr(*source, seen)
            given = self.output_type(*source)
            return f"{text}.Position" if given == "object" and wanted == "vector3" else text
        field = spec.get("fields", {}).get(port)
        if field is None and wanted == "object":
            return "self"
        if field is None:
            self.problems.append(f"{self.kind(node)}.{port}: не подключено")
            return "default"
        return literal(field["kind"], self.nodes[node].get("values", {}).get(port, field.get("default")))

    def output_type(self, node, port):
        """Тип выхода; у переменной «any» — по её полю Type (переменная-объект — объект)."""
        given = self.ports(node)[1].get(port)
        if given == "any" and self.kind(node) == "Variable":
            kind = self.nodes[node].get("values", {}).get("Type", "")
            return "array" if kind.endswith("[]") else {"Object": "object", "Vector3": "vector3"}.get(kind, given)
        if self.kind(node) == "Reroute":                # перегиб — тот же тип, что пришёл в него
            source = self.into(node, "In")
            return self.output_type(*source) if source else given
        if self.kind(node) in ("ForEach", "GetItem") and port in ("Item", "Value"):
            return self.items_of(node)
        return given

    def items_of(self, node):
        """Что лежит в массиве на входе Array: объект — чтобы элемент подключался туда, где нужно место."""
        source = self.into(node, "Array")
        if not source:
            return "any"
        if self.kind(source[0]) == "Variable":
            kind = self.nodes[source[0]].get("values", {}).get("Type", "")
            return {"Object[]": "object", "Vector3[]": "vector3"}.get(kind, "any")
        return self.spec(source[0]).get("items", "any")

    # --- порядок действий --------------------------------------------------------------------
    def chain(self, node, port, depth, seen=()):
        """Строки кода всего, что идёт после выхода port узла node."""
        lines = []
        for target in self.out(node, port):
            if target not in seen:
                lines += self.step(target, depth, (*seen, target))
        return lines

    def step(self, node, depth, seen):
        return [self.hit(node, INDENT * depth), *self._step(node, depth, seen)]

    def _step(self, node, depth, seen):
        kind, pad = self.kind(node), INDENT * depth
        if kind == "Branch":
            else_ = self.chain(node, "False", depth + 1, seen)
            return ([f"{pad}if ({self.input(node, 'If')})", f"{pad}{{", *self.chain(node, "True", depth + 1, seen), f"{pad}}}"]
                    + ([f"{pad}else", f"{pad}{{", *else_, f"{pad}}}"] if else_ else []))
        if kind in LOOPS:
            head = self.fill(LOOPS[kind], node)
            return ([f"{pad}{head}", f"{pad}{{", *self.chain(node, "Body", depth + 1, seen), *self._count(node, depth + 1), f"{pad}}}"]
                    + self.chain(node, "Completed", depth, seen))
        if kind == "Reroute":                           # перегиб провода порядка: просто дальше
            return self.chain(node, "Out", depth, seen)
        if kind == "Sequence":
            return self.chain(node, "First", depth, seen) + self.chain(node, "Then", depth, seen)
        if branch := self.spec(node).get("branch"):     # действие с ответом «получилось?» (SpendAction): ветвится, как Branch
            else_ = self.chain(node, "False", depth + 1, seen)
            return ([f"{pad}if ({self.fill(branch, node)})", f"{pad}{{", *self.chain(node, "True", depth + 1, seen), f"{pad}}}"]
                    + ([f"{pad}else", f"{pad}{{", *else_, f"{pad}}}"] if else_ else []))
        if kind == "Walk":                              # дошёл — продолжение, как после Delay (свой метод, его зовёт Grid.Walk)
            self.later.append(node)
            return [f'{pad}Grid.Walk(self, {self.input(node, "Path")}, {self.input(node, "Speed")}, "{self.owner}.{later_name(node)}");']
        if kind == "Delay":                             # дальше — через время: продолжение собирается в свой метод
            self.later.append(node)
            return [f'{pad}self.CallLater("{self.owner}.{later_name(node)}", {self.input(node, "Duration")});']
        if kind == "SendMessage":                       # интерфейс: значение — если к Value подведён провод
            v = self.nodes[node].get("values", {})
            value = f", {self.input(node, 'Value')}" if self.into(node, "Value") else ""
            return [f'{pad}{self.input(node, "Target")}.Send("{name_of(v.get("Interface", ""))}", "{name_of(v.get("Method", ""))}"{value});',
                    *self.chain(node, "Then", depth, seen)]
        if kind == "Call":
            return [*self._call(node, pad), *self.chain(node, "Then", depth, seen)]
        if kind == "Return":                            # из метода с результатом — значение, иначе просто выйти
            value = self.input(node, "Value") if self.into(node, "Value") else None
            if value and not self.returning:
                self.problems.append("Return: метод ничего не возвращает (Returns = none), значение не передать")
            return [f"{pad}return {value};" if value and self.returning else f"{pad}return default;" if self.returning else f"{pad}return;"]
        code = self.spec(node).get("code")
        own = [f"{pad}{self.fill(code, node)}"] if code else []
        return own + self.chain(node, "Then", depth, seen)


    def _call(self, node, pad):
        """Свой метод: все параметры (без провода — пустое значение), результат — в result_<узел>."""
        method = logic_ports.method_of(self.nodes[node], self.nodes)
        name = name_of(self.nodes[node].get("values", {}).get("Name", "Method"))
        if method is None:
            self.problems.append(f"Call {name}: нет узла Method с таким именем")
            return []
        values = method.get("values", {})
        args = ["self", *(self.input(node, p) if self.into(node, p) else "default" for p, _t in logic_ports.params(values))]
        call = f"{name}({', '.join(args)});"
        return [f"{pad}var result_{safe(node)} = {call}" if logic_ports.returns(values) != "none" else f"{pad}{call}"]

    def _count(self, node, depth):
        """У ForEach номер элемента: Index."""
        return [f"{INDENT * depth}index_{re.sub(r'\\W', '_', str(node))}++;"] if self.kind(node) == "ForEach" else []


class LogicCompiler:
    """Совместимое имя: граф + сборка компонента (logic_component.ComponentWriter)."""

    def __init__(self, nodes, name, faces=None):
        """faces — интерфейсы проекта (logic_interfaces.all_in): имя → методы."""
        from .logic_component import ComponentWriter
        self.graph, self.name = LogicGraph(nodes), name_of(name)
        self.graph.owner = self.name
        self.writer = ComponentWriter(self.graph, self.name, faces or {})

    @property
    def problems(self):
        return self.graph.problems

    def code(self, source=""):
        return self.writer.code(source)
