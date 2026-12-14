"""Из чего состоит компонент, собранный из графа «Логика»: поля-переменные, Update (OnStart, OnUpdate, OnButton),
касания (OnTriggerEnter… — методы, которые движок зовёт сам, docs/PHYSICS.md) и свои методы (узел Method): они
public, поэтому их можно выбрать в событии другого объекта — «＋ Что вызвать» (docs/EVENTS.md)."""
import re

from .. import schema
from .code import later_name, literal, name_of
from .waits import loop_name
from .. import asset_kinds
from . import ports as logic_ports
from . import types as logic_types
from .interfaces import head

# тип переменной → (тип C#, вид значения, где в узле значение); у объекта и события значения нет — их задают в «Свойствах»
TYPES = {"float": ("float", "float", "Float"), "bool": ("bool", "bool", "Bool"), "Vector3": ("Vector3", "vec3", "Vector"),
         "Color": ("Color", "color", "Color"), "Text": ("string", "str", "Text"), "Object": ("ObjectLink", None, None),
         "Event": ("GameEvent", None, None), "Prefab": ("PrefabLink", None, None), "float[]": ("float[]", "array", None), "bool[]": ("bool[]", "array", None),
         "Text[]": ("string[]", "array", None), "Vector3[]": ("Vector3[]", "array", None), "Object[]": ("ObjectLink[]", "array", None)}


def variable_type(kind):
    """Тип переменной → (тип C#, вид значения, где в узле значение). Свои типы и словари — из logic_types."""
    if kind in TYPES:
        return TYPES[kind]
    if asset_kinds.by_name(kind):                        # ассет (Timeline, Scene…): поле-ссылка, в «Свойствах» — выбор файла
        return (asset_kinds.link(asset_kinds.by_name(kind)), None, None)
    if logic_ports.is_component_object(kind):           # объект с этим компонентом
        return TYPES["Object"]
    if kind in logic_types.MAPS:
        return (f"System.Collections.Generic.Dictionary<string, {logic_types.csharp(logic_types.MAPS[kind])}>", "map", None)
    if kind in logic_types.known:                       # перечисление — в «Свойствах» объекта списком; структура — пустая
        return (logic_types.clean(kind), None, None)
    return TYPES["float"]


CONTACTS = ("OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit")


class ComponentWriter:
    def __init__(self, graph, name, faces):
        self.graph = graph
        self.name = name
        self.faces = faces

    def implemented(self):
        """Интерфейсы, которые обещает логика (узлы Implements); незнакомый — ошибка, а не сломанная сборка."""
        names = []
        for node in [i for i in self.graph.nodes if self.graph.kind(i) == "Implements"]:
            name = name_of(self.graph.nodes[node].get("values", {}).get("Interface", ""))
            if name not in self.faces:
                self.graph.problems.append(f"Implements {name}: нет такого интерфейса в проекте")
            elif name not in names:
                names.append(name)
        return names

    def promised(self):
        """Методы всех обещанных интерфейсов: имя → Takes. Что принимает метод, решает интерфейс."""
        return {name_of(m["Name"]): m["Takes"] for face in self.implemented() for m in self.faces[face]}

    def _run(self, node, port, depth):
        """Цепочка от события: сначала отметка, что событие сработало."""
        body = self.graph.chain(node, port, depth)
        return [self.graph.hit(node, "    " * depth), *body] if body else []

    def _events(self, event):
        return [i for i in self.graph.nodes if self.graph.spec(i).get("event") == event]

    def _params(self, body=()):
        """Что метод берёт у движка — только нужное: self стоит движку поиска объекта на каждый объект в кадре
        (замер 10.12, 10 000 объектов: 0,99 мс с ним против 0,76 мс без, LogicSpeedTests)."""
        text = "\n".join(body)
        found = [p for p, name in (("ObjectLink self", "self"), ("ref Transform transform", "transform"), ("in Time time", "time"), ("in GameInput input", "input"))
                 if re.search(rf"\b{name}\b", text)]
        return ", ".join(found)

    # --- поля -------------------------------------------------------------------------------------
    def fields(self):
        """Переменные — поля компонента: видны в «Свойствах» объекта; объект туда перетаскивают, событию — «＋ Что вызвать».
        Одна переменная в нескольких узлах — одно поле; начальное значение — у того узла, где его поменяли (не по
        умолчанию): узлы-«геттеры» той же переменной несут значение по умолчанию и не должны его перебивать."""
        spec = schema.LOGIC_SPECS["Variable"]["fields"]
        chosen = {}
        for node in sorted(i for i in self.graph.nodes if self.graph.spec(i).get("variable")):
            v = self.graph.nodes[node].get("values", {})
            name = name_of(v.get("Name", "Value"))
            kind = v.get("Type", "float")
            if name in chosen and chosen[name][1].get("Type", "float") != kind:
                self.graph.problems.append(f"Variable {name}: в двух узлах разные типы")
            slot = variable_type(kind)[2]
            changed = bool(slot) and v.get(slot, spec[slot]["default"]) != spec[slot]["default"]
            if name not in chosen or (changed and not chosen[name][2]):
                chosen[name] = (node, v, changed)
        result = []
        for name, (node, v, _changed) in sorted(chosen.items()):
            csharp, kind, slot = variable_type(v.get("Type", "float"))
            line = (f"    public {csharp} {name};" if kind is None else f"    public {csharp} {name} = [];" if kind == "array" else
                    f"    public {csharp} {name} = new();" if kind == "map" else
                    f"    public {csharp} {name} = {literal(kind, v.get(slot, spec[slot]['default']))};")
            if kind == "map" or v.get("Type") in logic_types.structs():      # в «Свойствах» их пока не показать — и не ругаться
                line = line.replace("    public ", "    [HideInInspector] public ", 1)
            if logic_ports.is_component_object(v.get("Type", "")):           # выбор — только объекты с этим компонентом
                line = line.replace("    public ", f'    [OnlyWith("{v["Type"]}")] public ', 1)
            result.append(f"{line} // @{node}")
        return result

    # --- методы -----------------------------------------------------------------------------------
    def update(self):
        body = []
        g = self.graph
        for node in self._events("update"):
            body += self._run(node, "Do", 2)
        for node in self._events("button"):
            v = g.nodes[node].get("values", {})
            body += [f"        if (input.{name_of(v.get('Action', 'Jump'))}.{v.get('When', 'Pressed')})", "        {", *self._run(node, "Do", 3), "        }"]
        return ["", f"    void Update({self._params(body)})", "    {", *body, "    }"] if body else []

    def start(self):
        """OnStart — настоящий Start движка: один раз, когда объект появился. Не проверка в каждом Update
        (её 10.12: «частые работы с Update ударят по fps» — логика только из OnStart в кадре не работает вовсе)."""
        body = [line for node in self._events("start") for line in self._run(node, "Do", 2)]
        return ["", f"    void Start({self._params(body)})", "    {", *body, "    }"] if body else []

    def contacts(self):
        """Касания: зона (Collider с IsTrigger) или удар. Выходы Other — кто, Point — где."""
        lines = []
        for method in CONTACTS:
            nodes = [i for i in self._events("contact") if self.graph.kind(i) == method]
            if nodes:
                body = [line for node in nodes for line in self._run(node, "Do", 2)]
                keep = ["        pgContact = contact;"] if any("CallLater" in b or "Grid.Walk" in b or "PgLoop_" in b or "PgLater_" in b for b in body) else []
                if keep:                                    # после ожидания касание берётся из поля (logic_waits)
                    self.graph.fields_extra["pgContact"] = "Contact"
                lines += ["", f"    void {method}({', '.join(['Contact contact', *filter(None, [self._params(body)])])})", "    {", *keep, *body, "    }"]
        return lines

    def methods(self):
        """Свои методы: public — их видно в событиях других объектов (если значение одно). Параметров сколько угодно,
        результат — по узлу Return. Место объекта берётся в начале и кладётся обратно в finally: и после return тоже."""
        lines = []
        seen = set()
        promised = self.promised()
        for node in self._events("method"):
            v = self.graph.nodes[node].get("values", {})
            name = name_of(v.get("Name", "Method"))
            if name in seen:
                self.graph.problems.append(f"Method {name}: два метода с одним именем")
                continue
            seen.add(name)
            lines += self._method(node, name, promised)
        # до продолжений: Delay и Walk внутри них тоже должны попасть в список later
        for node in self._events("callback"):            # методы, которые зовёт движок: OnTurnStart, OnTurnEnd
            name = self.graph.spec(node)["method"]
            if name not in seen:
                seen.add(name)
                lines += self._method(node, name, {})
        lines += self._waiting()
        for name, takes in promised.items():            # обещанное, но не нарисованное — пустым: интерфейс выполнен
            if name not in seen:
                lines += ["", f"    public {head(name, takes)} {{ }}"]
        return lines

    def _waiting(self):
        """Продолжения после Delay и Walk и круги циклов по шагам (logic_waits). Каждое может добавить новые — до конца."""
        lines = []
        done = (0, 0)
        while done != (len(self.graph.later), len(self.graph.loops)):
            later, loops = done
            done = (len(self.graph.later), len(self.graph.loops))
            for node, tail in self.graph.later[later:]:
                self.graph.tails.append(tail)
                body = self.graph.chain(node, "Completed", 2)
                self.graph.tails.pop()
                if tail and "PgLoop_" in tail:          # дождались — стек чистый, счёт кругов подряд заново
                    body = [f"        pgDepth_{tail.split('PgLoop_')[1].split('(')[0]} = 0;", *body]
                lines += self._after_wait(later_name(node), body)
            for node, tail in self.graph.loops[loops:]:
                lines += self._after_wait(loop_name(node), self.graph.loop_body(node, tail))
        return lines

    def _after_wait(self, name, body):
        """Метод, который зовёт движок позже: место объекта, время; касание и кнопки — те, что были (поле pgContact, ввод сейчас)."""
        text = "\n".join(body)
        saved = ["        var contact = pgContact;"] if re.search(r"\bcontact\b", text) else []
        saved += ["        var input = InputValue<GameInput>.Current;"] if re.search(r"\binput\b", text) else []
        if saved[:1] and "contact" in saved[0]:
            self.graph.fields_extra["pgContact"] = "Contact"
        return ["", f"    public void {name}(ObjectLink self)", "    {", "        var transform = self.Get<Transform>();",
                "        var time = World.Current?.Time ?? default;", *saved, *body, "        self.Set(transform);", "    }"]

    def _method(self, node, name, promised):
        v = self.graph.nodes[node].get("values", {})
        args = logic_ports.params(v)
        result = logic_ports.returns(v)
        if name in promised:                            # интерфейс решает, что метод принимает
            takes = promised[name]
            args = [("Value", takes)] if takes != "none" else []
            result = "none"
        signature = ", ".join(["ObjectLink self", *(f"{logic_ports.csharp(t)} arg_{name_of(a)}" for a, t in args)])
        kind = logic_ports.csharp(result) if result != "none" else "void"
        self.graph.returning = kind != "void"
        body = self._run(node, "Do", 3)
        self.graph.returning = False
        return ["", f"    public {kind} {name}({signature})", "    {", "        var transform = self.Get<Transform>();",
                "        var time = World.Current?.Time ?? default;", "        try", "        {", *body, "        }",
                "        finally", "        {", "            self.Set(transform);", "        }",
                *(["        return default;"] if kind != "void" else []), "    }"]

    # --- файл -------------------------------------------------------------------------------------
    def code(self, source=""):
        """Текст файла .cs. Тело — сначала: какие узлы отмечать, становится известно, когда оно собрано."""
        body = [*self.start(), *self.update(), *self.contacts(), *self.methods()]
        extra = [f"    private {kind} {name}{' = []' if kind.endswith('[]') else ''};" for name, kind in sorted(self.graph.fields_extra.items())]
        if wires := self.graph.wires_known():           # значения проводов при остановке (logic_debugger)
            extra += ["    private object?[] PgWires() => [" + ", ".join(f'"{w}", (object)({e})' for w, e in wires.items()) + "];"]     # состояние циклов по шагам, касание
        nodes = ", ".join(f'"{n}"' for n in self.graph.traced)
        trace = [f'    private const string PgGraph = "{source or self.name}";',
                 f"    private static readonly bool[] PgTrace = LogicTrace.Register(PgGraph, [{nodes}]);",
                 f"    private static readonly bool[] PgBreak = LogicTrace.Breaks(PgGraph, [{nodes}]);"] if nodes else []
        return "\n".join([
            f"// Собрано из графа «Логика» {source} — правь граф, а не этот файл: он пишется заново при сохранении.",
            "#pragma warning disable CS0162 // после return в методе с результатом — запасной return default",
            "using System;",
            "using System.Numerics;",
            "using PG;",
            *(f"using {ns};" for ns in logic_types.namespaces()),      # свои типы из кода в пространстве имён
            "",
            f"public partial struct {self.name} : {', '.join(['IComponent', *self.implemented()])}",
            "{",
            *self.fields(),
            *trace,
            *extra,
            *body,
            "}",
            "",
        ])
