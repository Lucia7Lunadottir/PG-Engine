"""
Встроенные узлы «Логики», написанные на C# (её решение 14.12: узел — обычный метод, а не запись в JSON).

Где сами узлы: engine/src/PG.Game/Logic/Nodes/<Раздел>/<Узел>.cs — метод с [LogicNode] и описанием ///.
Движок при сборке (engine/build.sh) описывает их в data/generated/builtin_nodes.json — этот файл руками не правят.
Здесь из описания получается узел того же вида, что у конструкций (LogicNodeGraph в generated/graph_kinds.json), поэтому остальной редактор
(поиск узлов, сборщик графа, «Свойства» узла) разницы не видит.

Граф с таким узлом зовёт метод напрямую: узел Add → global::PG.Logic.MathNodes.Add($A, $B).
Если у метода несколько версий (перегрузки), C# сам выберет подходящую по тому, что подведено к входам.
"""
import json
from pathlib import Path

from .. import asset_kinds

CATALOG = Path(__file__).resolve().parents[2] / "data" / "generated" / "builtin_nodes.json"

# тип «Логики» → тип кружка на узле
PORT = {"float": "float", "int": "float", "bool": "bool", "Text": "string", "Vector3": "vector3",
        "Color": "color", "Object": "object", "any": "any"}
# ассеты (asset:Timeline…, core/asset_kinds.py): кружок того же вида, поле — выбор файла, в код — ссылкой

# тип «Логики» → поле на узле, пока провод не подведён (значение по умолчанию — если в C# его нет)
FIELD = {"float": ("float", 0), "int": ("int", 0), "bool": ("bool", False), "Text": ("str", ""),
         "Vector3": ("vec3", [0, 0, 0]), "Color": ("color", "#ffffff")}


def load(path=CATALOG):
    """Все встроенные узлы из описания: {имя: описание узла}. Файла нет (движок ещё не собирали) — пусто."""
    try:
        raw = json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}
    return {name: spec_of(about) for name, about in raw.items()}


def spec_of(about):
    """Описание метода → узел: входы — параметры, без результата — действие (Do → Then), с результатом — Result."""
    params = about["params"]
    ins = {param["name"]: port(param["kind"]) for param in params}
    spec = {
        "category": about["category"] or "Math",
        "tip": about.get("tip", ""),
        "builtin": True,
        "fields": {param["name"]: _field(param) for param in params if param["field"] in FIELD or asset_kinds.is_asset(param["field"])},
    }
    call = f"{about['call']}({', '.join(_argument(param) for param in params)})"
    if about["returns"] == "none":
        return {**spec, "in": {"Do": "flow", **ins}, "out": {"Then": "flow"}, "code": f"{call};"}
    out = about.get("out", "Result")                 # у некоторых узлов выход — Value: так подключены старые графы
    return {**spec, "in": ins, "out": {out: port(about["returns"])}, "expr": call}


def port(kind):
    """Тип «Логики» → кружок: массивы (Text[], Vector3[]…) — кружок array, ассет — свой (asset:Timeline)."""
    if kind.endswith("[]"):
        return "array"
    return kind if asset_kinds.is_asset(kind) else PORT.get(kind, "any")


def _argument(param):
    """Как вход попадает в вызов: $Имя — сборщик графа подставит провод или значение поля. int — с приведением."""
    if param["kind"] == "int":
        return f"(int)(${param['name']})"
    return f"${param['name']}"


def _field(param):
    """Поле узла для входа: вид и значение по умолчанию; [Choice(...)] — выпадающий список; ассет — выбор файла."""
    if asset_kinds.is_asset(param["field"]):
        return asset_kinds.field(param["field"])
    kind, default = FIELD[param["field"]]
    field = {"kind": kind, "default": param.get("default", default)}
    if param.get("lines"):
        field["lines"] = True                          # [TextArea]: поле в несколько строк
    if "options" in param:
        field = {"kind": "enum", "default": param.get("default", param["options"][0]), "options": param["options"]}
    return field
