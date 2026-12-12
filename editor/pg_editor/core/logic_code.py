"""Граф «Логика» (Blueprint, её 10.12: «редактор графов не готов») → обычный компонент C#. Граф не исполняется
по узлам, а собирается в код, поэтому не медленнее написанного руками (docs/WWT.md, «Один редактор графов»).

Узлы описаны в data/logic_nodes.json. Белые провода (flow) — порядок действий, цветные — значения.
В шаблоне узла: $Порт — значение входа (провод или число из поля узла), %Поле — текст поля как есть.
У узла с несколькими выходами-значениями (касание: Other, Point) — свой текст на каждый выход: "outs".
Здесь — значения и порядок действий; из чего состоит весь компонент — logic_component.py."""
import re

from . import logic_ports, schema
from .logic_calls import CALLS, Calls
from .logic_names import later_name, name_of, safe  # noqa: F401  (их берут отсюда и другие модули)
from .logic_waits import WaitingLoops

FLOW = "flow"
# циклы: заголовок; While с предохранителем — бесконечный цикл не повесит игру
LOOPS = {"ForEach": "int index_@ = 0; foreach (var item_@ in $Array)",
         "ForLoop": "for (int i_@ = (int)$First; i_@ <= (int)$Last; i_@++)",
         "While": "for (int guard_@ = 0; guard_@ < 100000 && ($If); guard_@++)"}
INDENT = "    "
# перевод типа на проводе (schema.CONVERTIBLE): (что пришло, что нужно) → выражение C#
CONVERT = {("float", "string"): "PgValue.Text({})", ("bool", "string"): "PgValue.Text({})", ("vector3", "string"): "PgValue.Text({})",
           ("object", "string"): "PgValue.Text({})", ("color", "string"): "PgValue.Text({})", ("bool", "float"): "(({}) ? 1f : 0f)",
           ("float", "bool"): "(({}) != 0f)", ("string", "float"): "PgValue.Number({})", ("string", "bool"): "PgValue.Truth({})",
           ("object", "vector3"): "{}.Position"}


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
    escaped = str(value).replace("\\", "\\\\").replace('"', '\\"')
    # перенос строки внутри "…" C# не соберёт: многострочный текст (Log, надпись) — через \n
    return '"' + escaped.replace("\r\n", "\\n").replace("\n", "\\n").replace("\r", "\\n").replace("\t", "\\t") + '"'


class LogicGraph(Calls, WaitingLoops):
    """Граф и то, как из его узлов получаются выражения и строки кода."""

    def __init__(self, nodes):
        self.problems = []
        self.nodes = {i: n for i, n in nodes.items() if n.get("type") != "link"}
        self.links = [n for n in nodes.values() if n.get("type") == "link"]
        self.wire_ids = {i: n for i, n in nodes.items() if n.get("type") == "link"}       # провода с номерами: подписи при остановке
        self.specs = schema.LOGIC_SPECS
        self.owner, self.later = "Logic", []          # имя компонента; узлы Delay — их продолжения станут методами
        self.traced = []                              # узлы с галочкой «сработал» (LogicTrace: подсветка в редакторе)
        self.returning = False                        # сейчас собирается метод с результатом: Return отдаёт значение
        self.tails, self.loops, self.stepped, self.fields_extra = [], [], set(), {}     # циклы по шагам (logic_waits)

    def hit(self, node, pad):
        """Строка «узел сработал»: одна запись в массив, в кадре почти ничего не стоит."""
        if node not in self.traced:
            self.traced.append(node)
        k = self.traced.index(node)                   # писать, только если ещё нет: много потоков, одна строка кэша
        call, wires = ("StopWith", ", PgWires()") if self.wires_known() else ("Stop", "")      # провода — для подписей на них
        stop = f"if (PgBreak[{k}]) LogicTrace.{call}(PgGraph, \"{node}\"{wires}{''.join(', ' + p for p in self._watch(node))});"     # точка остановки (пункт 4)
        return f"{pad}if (!PgTrace[{k}]) PgTrace[{k}] = true; {stop} // @{node}"      # метка: ошибка C# в этом месте — к узлу (logic_errors)

    # что в выражении провода — только из места вызова: такой провод в PgWires не посчитать
    LOCAL = re.compile(r"\b(self|transform|time|input|contact|part|(item|index|i|guard|arg|result|spawned|pgItems|pgAt)_\w+)\b")

    def wires_known(self):
        """Провода-значения, которые можно посчитать в любой миг (переменные и математика над ними): {номер: выражение}.
        Им не нужны ни объект, ни его место, ни время — поэтому и самим методам игры ничего лишнего не передаётся."""
        if getattr(self, "_wires", None) is None:
            self._wires, problems = {}, list(self.problems)
            for wire, v in self.wire_ids.items():
                if v["from"][0] in self.nodes and self.ports(v["from"][0])[1].get(v["from"][1]) not in (None, "flow"):
                    text = self.expr(*v["from"])
                    if not self.LOCAL.search(text) and "%" not in text:
                        self._wires[wire] = text
            self.problems[:] = problems                 # пробные выражения не должны добавлять ошибок
        return self._wires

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

    def out_to(self, node, port):
        """Кому идёт выход flow и в какой вход: [(узел, вход)]."""
        return [(link["to"][0], link["to"][1]) for link in self.links if link["from"] == [node, port] and link["to"][0] in self.nodes]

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
        if node in self.stepped and port in ("Item", "Index"):
            return self.stepwise_expr(node, port)       # цикл по шагам: элемент и номер — из полей
        if self.kind(node) == "Method" and port != "Do":
            return f"arg_{name_of(port)}"               # параметр своего метода
        if self.kind(node) == "Make":                   # своя структура из полей (logic_types)
            from .logic_types import clean, members
            ints = {name for name, kind in members(self.nodes[node].get("values", {}).get("Type", "")) if kind == "int"}
            value = lambda p: f"(int)({self.input(node, p, (*seen, node))})" if p in ints else self.input(node, p, (*seen, node))     # noqa: E731
            parts = ", ".join(f"{p} = {value(p)}" for p in self.ports(node)[0] if self.into(node, p))
            return f"new {clean(self.nodes[node].get('values', {}).get('Type', ''))} {{ {parts} }}"
        if self.kind(node) == "Split":
            return f"({self.input(node, 'Value', (*seen, node))}).{port}"
        if self.kind(node) in ("Call", "CallOn") and port == "Result":
            return f"result_{safe(node)}"               # что вернул вызов (var перед вызовом, LogicGraph._call)
        template = spec.get("outs", {}).get(port) or spec.get("expr", "default")
        return self.fill(template, node, (*seen, node))

    def fill(self, template, node, seen=()):
        values = self.nodes[node].get("values", {})
        template = template.replace("@", re.sub(r"\W", "_", str(node)))        # @ — свой у каждого узла (переменная цикла)
        text = re.sub(r"%(\w+)", lambda m: self._field_text(values, m), template)
        return re.sub(r"\$(\w+)", lambda m: self.input(node, m.group(1), seen), text)

    @staticmethod
    def _field_text(values, m):
        """%Поле: в кавычках — текст как есть; в коде — имя C#, очищенное так же, как у объявления (её 12.12: переменная
        «Target Distance» объявлялась TargetDistance, а читалась «Target Distance» — C# не собирался)."""
        value, quoted = values.get(m.group(1), ""), m.string[:m.start()].count('"') % 2 == 1
        if quoted or not isinstance(value, str) or not value or m.group(1) == "Op":
            return str(value)
        return name_of(value)

    def input(self, node, port, seen=()):
        """Значение входа: по проводу или из поля узла; объект во вход-место — его место (.Position)."""
        source, spec = self.into(node, port), self.spec(node)
        wanted = self.ports(node)[0].get(port)
        if source:
            text = self.expr(*source, seen)
            given = self.output_type(*source)
            if self.kind(node) == "SetVariable" and port == "Value":        # тип того, во что кладём: число в текст — текстом
                wanted = self._variable_type(self.nodes[node].get("values", {}).get("Name", ""))
            if wanted == "any" and given == "bool" and self.kind(node) in ("Add", "Subtract", "Multiply", "Divide"):
                wanted = "float"                        # галочка в математике — 1 или 0, иначе C# не соберётся
            return CONVERT[given, wanted].format(text) if (given, wanted) in CONVERT else text      # перевод типа на проводе
        field = spec.get("fields", {}).get(port)
        if field is None and wanted == "object":
            return "self"
        if field is None:
            self.problems.append(f"{self.kind(node)}.{port}: не подключено")
            return "default"
        return literal(field["kind"], self.nodes[node].get("values", {}).get(port, field.get("default")))

    def _variable_type(self, name):
        """Тип порта переменной с таким именем в графе; не нашли — «any» (без перевода)."""
        for v in self.nodes.values():
            if v.get("type") == "Variable" and v.get("values", {}).get("Name") == name:
                kind = v.get("values", {}).get("Type", "float")
                return {"float": "float", "bool": "bool", "Text": "string", "Vector3": "vector3", "Color": "color", "Object": "object"}.get(kind, "any")
        return "any"

    def output_type(self, node, port):
        """Тип выхода; у переменной «any» — по её полю Type (переменная-объект — объект)."""
        given = self.ports(node)[1].get(port)
        if given == "any" and self.kind(node) == "Variable":
            kind = self.nodes[node].get("values", {}).get("Type", "")
            return "array" if kind.endswith("[]") else {"Object": "object", "Vector3": "vector3", "float": "float", "bool": "bool",
                                                        "Text": "string", "Color": "color"}.get(kind, given)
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
        lines, targets = [], self.out(node, port)
        for target, came in self.out_to(node, port):
            if target not in seen:
                lines += self.step(target, depth, (*seen, target), came)
        if not targets and self.tails and self.tails[-1]:            # конец пути в теле цикла по шагам — следующий круг
            lines.append(f"{INDENT * depth}{self.tails[-1]}")
        return lines

    def quiet(self, make):
        """Собрать кусок без хвоста: его путь не последний (Sequence.First, тело обычного цикла C#)."""
        self.tails.append(None)
        try:
            return make()
        finally:
            self.tails.pop()

    def step(self, node, depth, seen, came="Do"):
        """came — в какой вход пришёл белый провод (у Merge их несколько)."""
        if self.kind(node) == "Merge":
            return [self.hit(node, INDENT * depth), *self.merge(node, came, INDENT * depth)]
        return [self.hit(node, INDENT * depth), *self._step(node, depth, seen)]

    def _step(self, node, depth, seen):
        kind, pad = self.kind(node), INDENT * depth
        if self.spec(node).get("missing"):              # метод [LogicNode] удалили: узел-пустышка (project_nodes.stale)
            self.problems.append(f"{kind}: такого метода с [LogicNode] больше нет в скриптах проекта")
            return []
        if kind in ("Branch",) or self.spec(node).get("branch"):        # «получилось?» (SpendAction) ветвится, как Branch
            test = self.input(node, "If") if kind == "Branch" else self.fill(self.spec(node)["branch"], node)
            else_ = self.chain(node, "False", depth + 1, seen)
            return ([f"{pad}if ({test})", f"{pad}{{", *self.chain(node, "True", depth + 1, seen), f"{pad}}}"]
                    + ([f"{pad}else", f"{pad}{{", *else_, f"{pad}}}"] if else_ else []))
        if kind in ("ForEach", "ForLoop", "While") and self.waits(node, "Body"):    # в теле ждут — цикл по шагам (logic_waits)
            self.stepped.add(node)
            return self.stepwise(node, pad)
        if kind in LOOPS:
            head = self.fill(LOOPS[kind], node)
            body = self.quiet(lambda: self.chain(node, "Body", depth + 1, seen))
            return [f"{pad}{head}", f"{pad}{{", *body, *self._count(node, depth + 1), f"{pad}}}"] + self.chain(node, "Completed", depth, seen)
        if kind == "Reroute":                           # перегиб провода порядка: просто дальше
            return self.chain(node, "Out", depth, seen)
        if kind == "Sequence":
            return self.quiet(lambda: self.chain(node, "First", depth, seen)) + self.chain(node, "Then", depth, seen)
        if kind in ("Walk", "Delay"):                   # продолжение — свой метод, его потом зовёт движок (logic_calls)
            return self.wait(node, pad)
        if kind == "Break" and (stop := self.stop_loop(pad)):
            return stop
        if kind == "Return":
            return self.give_back(node, pad)
        own = CALLS[kind](self, node, pad) if kind in CALLS else ([f"{pad}{self.fill(code, node)}"] if (code := self.spec(node).get("code")) else [])
        return own + self.chain(node, "Then", depth, seen)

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
        text = self.writer.code(source)
        self._unwired()
        return text

    def _unwired(self):
        """Действие без белого провода в Do не выполнится никогда (её 12.12: Branch → Log не срабатывал, потому что
        от OnTriggerEnter к Branch не было провода, а сборка молчала)."""
        g = self.graph
        for node in g.nodes:
            if g.ports(node)[0].get("Do") == "flow" and not g.into(node, "Do"):
                g.problems.append(f"{g.kind(node)}: к входу Do не подходит белый провод — узел не сработает")
