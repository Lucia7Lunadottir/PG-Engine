"""Из чего состоит компонент, собранный из графа «Логика»: поля-переменные, Update (OnStart, OnUpdate, OnButton),
касания (OnTriggerEnter… — методы, которые движок зовёт сам, docs/PHYSICS.md) и свои методы (узел Method): они
public, поэтому их можно выбрать в событии другого объекта — «＋ Что вызвать» (docs/EVENTS.md)."""
from . import schema
from .logic_code import literal, name_of

# тип переменной → (тип C#, вид значения, где в узле значение); у объекта и события значения нет — их задают в «Свойствах»
TYPES = {"float": ("float", "float", "Float"), "bool": ("bool", "bool", "Bool"), "Vector3": ("Vector3", "vec3", "Vector"),
         "Color": ("Color", "color", "Color"), "Text": ("string", "str", "Text"), "Object": ("ObjectLink", None, None),
         "Event": ("GameEvent", None, None), "float[]": ("float[]", "array", None), "bool[]": ("bool[]", "array", None),
         "Text[]": ("string[]", "array", None), "Vector3[]": ("Vector3[]", "array", None), "Object[]": ("ObjectLink[]", "array", None)}
# что метод может принять от события: одно значение (EVENTS.md)
TAKES = {"none": "", "float": "float", "bool": "bool", "Text": "string", "Object": "ObjectLink"}
CONTACTS = ("OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit")


class ComponentWriter:
    def __init__(self, graph, name):
        self.graph, self.name = graph, name

    def _events(self, event):
        return [i for i in self.graph.nodes if self.graph.spec(i).get("event") == event]

    def _params(self):
        uses = any(s.get("input") or s.get("event") == "button" for s in map(self.graph.spec, self.graph.nodes))
        return "ref Transform transform, in Time time" + (", in GameInput input" if uses else "")

    # --- поля -------------------------------------------------------------------------------------
    def fields(self):
        """Переменные — поля компонента: видны в «Свойствах» объекта; объект туда перетаскивают, событию — «＋ Что вызвать»."""
        lines, spec = [], schema.LOGIC_SPECS["Variable"]["fields"]
        for node in [i for i in self.graph.nodes if self.graph.spec(i).get("variable")]:
            v = self.graph.nodes[node].get("values", {})
            csharp, kind, slot = TYPES.get(v.get("Type", "float"), TYPES["float"])
            name = name_of(v.get("Name", "Value"))
            lines.append(f"    public {csharp} {name};" if kind is None else f"    public {csharp} {name} = [];" if kind == "array" else
                         f"    public {csharp} {name} = {literal(kind, v.get(slot, spec[slot]['default']))};")
        return sorted(set(lines))

    # --- методы -----------------------------------------------------------------------------------
    def update(self):
        body, g = [], self.graph
        start = [line for node in self._events("start") for line in g.chain(node, "Do", 3)]
        if start:
            body += ["        if (!started)", "        {", "            started = true;", *start, "        }"]
        for node in self._events("update"):
            body += g.chain(node, "Do", 2)
        for node in self._events("button"):
            v = g.nodes[node].get("values", {})
            body += [f"        if (input.{name_of(v.get('Action', 'Jump'))}.{v.get('When', 'Pressed')})", "        {", *g.chain(node, "Do", 3), "        }"]
        return ["", f"    void Update(ObjectLink self, {self._params()})", "    {", *body, "    }"] if body else []

    def contacts(self):
        """Касания: зона (Collider с IsTrigger) или удар. Выходы Other — кто, Point — где."""
        lines = []
        for method in CONTACTS:
            nodes = [i for i in self._events("contact") if self.graph.kind(i) == method]
            if nodes:
                body = [line for node in nodes for line in self.graph.chain(node, "Do", 2)]
                lines += ["", f"    void {method}(Contact contact, ObjectLink self, {self._params()})", "    {", *body, "    }"]
        return lines

    def methods(self):
        """Свои методы: public — их видно в событиях других объектов. Место объекта берётся и кладётся обратно через self."""
        lines, seen = [], set()
        for node in self._events("method"):
            v = self.graph.nodes[node].get("values", {})
            name, takes = name_of(v.get("Name", "Method")), TAKES.get(v.get("Takes", "none"), "")
            if name in seen:
                self.graph.problems.append(f"Method {name}: два метода с одним именем")
                continue
            seen.add(name)
            head = f"ObjectLink self{f', {takes} value' if takes else ''}"
            lines += ["", f"    public void {name}({head})", "    {", "        var transform = self.Get<Transform>();",
                      "        var time = World.Current?.Time ?? default;", *self.graph.chain(node, "Do", 2),
                      "        self.Set(transform);", "    }"]
        return lines

    # --- файл -------------------------------------------------------------------------------------
    def code(self, source=""):
        """Текст файла .cs."""
        return "\n".join([
            f"// Собрано из графа «Логика» {source} — правь граф, а не этот файл: он пишется заново при сохранении.",
            "using System;",
            "using System.Numerics;",
            "using PG;",
            "",
            f"public partial struct {self.name} : IComponent",
            "{",
            *self.fields(),
            "    private bool started;",
            *self.update(),
            *self.contacts(),
            *self.methods(),
            "}",
            "",
        ])
