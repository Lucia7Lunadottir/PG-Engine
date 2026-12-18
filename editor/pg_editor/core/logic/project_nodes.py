"""Узлы «Логики» из C#-кода проекта (её 12.12: «можно ли делать кастомные ноды для отдельного проекта»).

Метод с [LogicNode] в скрипте проекта движок описывает после сборки (Link/LogicNodes.cs): класс, параметры, результат.
Здесь из описания получается обычный узел — такой же, как конструкции (engine/src/PG.LogicGraph/Constructs): входы — параметры, без результата —
действие (Do → Then), с результатом — значение (Result). Код узла зовёт метод напрямую: «global::Bank.Pay($Who, $Sum)».

Метод удалили, а узел в графе остался — граф всё равно открывается: узел становится «пропавшим» (stale) с кружками по
его проводам, а сборка пишет в «Консоль», что метода нет. Провода не теряются, пока метод не вернут."""
from .. import schema

PREFIX = "node:"
PROBLEMS = "nodeproblems:"
PORT = {"float": "float", "int": "float", "bool": "bool", "Text": "string", "Vector3": "vector3", "Color": "color", "Object": "object"}
FIELD = {"float": {"kind": "float", "default": 0}, "int": {"kind": "int", "default": 0}, "bool": {"kind": "bool", "default": False},
         "Text": {"kind": "str", "default": ""}, "Vector3": {"kind": "vec3", "default": [0, 0, 0]}, "Color": {"kind": "color", "default": "#ffffff"}}
MISSING = "Missing"
_mine = set()                                   # имена узлов, пришедших из кода проекта (и пропавших): их заменяет новая сборка


def port(kind):
    return "array" if kind.endswith("[]") else PORT.get(kind, "float")


def spec_of(about):
    """Описание метода → узел в том же виде, что у конструкций."""
    params = [tuple(param) for param in about["params"]]
    returns = about["returns"]
    args = ", ".join(f"(int)(${name})" if kind == "int" else f"${name}" for name, kind in params)
    call = f"{about['call']}({args})"
    ins = {name: port(kind) for name, kind in params}
    spec = {"category": about["category"] or "Project", "tip": about.get("tip", ""), "project": True,
            "fields": {name: dict(FIELD[kind]) for name, kind in params if kind in FIELD}}
    if returns == "none":
        return {**spec, "in": {"Do": "flow", **ins}, "out": {"Then": "flow"}, "code": f"{call};"}
    return {**spec, "in": ins, "out": {"Result": port(returns)}, "expr": call}


def use(raw):
    """Новая сборка рассказала, какие узлы есть в коде: прежние проектные забыть, эти — добавить."""
    forget()
    for key, about in raw.items():
        if key.startswith(PREFIX):
            _add(key.removeprefix(PREFIX), spec_of(about))


def problems(raw):
    """Помеченные [LogicNode], но неподходящие методы: что не так."""
    return [str(problem) for problem in raw.get(PROBLEMS, {}).values()]


def forget():
    for name in _mine:
        schema.LOGIC_SPECS.pop(name, None)
        schema.GRAPHS["logic"].pop(name, None)
    _mine.clear()


def stale(kind, inputs, outputs):
    """Узла kind нет (метод удалили): пустышка с кружками по проводам, чтобы граф открылся и провода уцелели."""
    flows = {"Do", "Then"}
    _add(kind, {"category": MISSING, "missing": True, "in": {input: "flow" if input in flows else "any" for input in inputs},
                "out": {output: "flow" if output in flows else "any" for output in outputs}})


def _add(name, spec):
    _mine.add(name)
    schema.LOGIC_SPECS[name] = spec
    schema.GRAPHS["logic"][name] = schema.NodeType(name, spec["category"], spec["in"], spec["out"],
                                                   schema.fields_of(spec.get("fields", {})))
