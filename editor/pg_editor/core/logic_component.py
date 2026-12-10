"""Из чего состоит компонент, собранный из графа «Логика»: поля-переменные, Update (OnStart, OnUpdate, OnButton),
касания (OnTriggerEnter… — методы, которые движок зовёт сам, docs/PHYSICS.md) и свои методы (узел Method): они
public, поэтому их можно выбрать в событии другого объекта — «＋ Что вызвать» (docs/EVENTS.md)."""
import re

from . import schema
from .logic_code import later_name, literal, name_of
from . import logic_ports
from .logic_interfaces import head

# тип переменной → (тип C#, вид значения, где в узле значение); у объекта и события значения нет — их задают в «Свойствах»
TYPES = {"float": ("float", "float", "Float"), "bool": ("bool", "bool", "Bool"), "Vector3": ("Vector3", "vec3", "Vector"),
         "Color": ("Color", "color", "Color"), "Text": ("string", "str", "Text"), "Object": ("ObjectLink", None, None),
         "Event": ("GameEvent", None, None), "Prefab": ("PrefabLink", None, None), "float[]": ("float[]", "array", None), "bool[]": ("bool[]", "array", None),
         "Text[]": ("string[]", "array", None), "Vector3[]": ("Vector3[]", "array", None), "Object[]": ("ObjectLink[]", "array", None)}
CONTACTS = ("OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit")


class ComponentWriter:
    def __init__(self, graph, name, faces):
        self.graph, self.name, self.faces = graph, name, faces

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
        """Переменные — поля компонента: видны в «Свойствах» объекта; объект туда перетаскивают, событию — «＋ Что вызвать»."""
        lines, spec = [], schema.LOGIC_SPECS["Variable"]["fields"]
        for node in [i for i in self.graph.nodes if self.graph.spec(i).get("variable")]:
            v = self.graph.nodes[node].get("values", {})
            csharp, kind, slot = TYPES.get(v.get("Type", "float"), TYPES["float"])
            name = name_of(v.get("Name", "Value"))
            line = (f"    public {csharp} {name};" if kind is None else f"    public {csharp} {name} = [];" if kind == "array" else
                    f"    public {csharp} {name} = {literal(kind, v.get(slot, spec[slot]['default']))};")
            lines.append((line, node))
        seen, result = set(), []
        for line, node in sorted(lines):                # одна переменная в двух узлах — одно поле
            if line not in seen:
                seen.add(line)
                result.append(f"{line} // @{node}")
        return result

    # --- методы -----------------------------------------------------------------------------------
    def update(self):
        body, g = [], self.graph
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
                lines += ["", f"    void {method}({', '.join(['Contact contact', *filter(None, [self._params(body)])])})", "    {", *body, "    }"]
        return lines

    def methods(self):
        """Свои методы: public — их видно в событиях других объектов (если значение одно). Параметров сколько угодно,
        результат — по узлу Return. Место объекта берётся в начале и кладётся обратно в finally: и после return тоже."""
        lines, seen, promised = [], set(), self.promised()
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
        done = 0
        while done < len(self.graph.later):           # Delay внутри продолжения добавит ещё одно
            node = self.graph.later[done]
            done += 1
            body = self.graph.chain(node, "Completed", 2)
            if any(re.search(r"\b(contact|input)\b", line) for line in body):
                self.graph.problems.append("Delay: после ожидания касания и кнопки уже нет — возьми их до Delay в переменную")
            lines += ["", f"    public void {later_name(node)}(ObjectLink self)", "    {", "        var transform = self.Get<Transform>();",
                      "        var time = World.Current?.Time ?? default;", *body, "        self.Set(transform);", "    }"]
        for name, takes in promised.items():            # обещанное, но не нарисованное — пустым: интерфейс выполнен
            if name not in seen:
                lines += ["", f"    public {head(name, takes)} {{ }}"]
        return lines

    def _method(self, node, name, promised):
        v = self.graph.nodes[node].get("values", {})
        args, result = logic_ports.params(v), logic_ports.returns(v)
        if name in promised:                            # интерфейс решает, что метод принимает
            takes = promised[name]
            args, result = ([("Value", takes)] if takes != "none" else []), "none"
        signature = ", ".join(["ObjectLink self", *(f"{logic_ports.CSHARP.get(t, 'float')} arg_{name_of(a)}" for a, t in args)])
        kind = logic_ports.CSHARP.get(result, "void") if result != "none" else "void"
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
        nodes = ", ".join(f'"{n}"' for n in self.graph.traced)
        trace = [f'    private const string PgGraph = "{source or self.name}";',
                 f"    private static readonly bool[] PgTrace = LogicTrace.Register(PgGraph, [{nodes}]);",
                 f"    private static readonly bool[] PgBreak = LogicTrace.Breaks(PgGraph, [{nodes}]);"] if nodes else []
        return "\n".join([
            f"// Собрано из графа «Логика» {source} — правь граф, а не этот файл: он пишется заново при сохранении.",
            "using System;",
            "using System.Numerics;",
            "using PG;",
            "",
            f"public partial struct {self.name} : {', '.join(['IComponent', *self.implemented()])}",
            "{",
            *self.fields(),
            *trace,
            *body,
            "}",
            "",
        ])
