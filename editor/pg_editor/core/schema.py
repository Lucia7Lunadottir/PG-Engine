"""Описание данных: какие бывают компоненты, элементы UI и узлы графов.

Встроенные компоненты описаны на C# — struct с [AddComponentMenu] в движке (её решение 14.12); сборка движка
пишет их поля в data/generated/components.json, этот файл руками не правят. Узлы «Логики» — тоже на C#
(core/logic/builtin_nodes.py). Остальное (узлы шейдеров и VFX, настройки проекта) пока в data/*.json.
"""
from copy import deepcopy
from dataclasses import dataclass
import json
import re

from pathlib import Path

from . import asset_kinds
from .logic import builtin_nodes

ROOT = Path(__file__).resolve().parents[1]


@dataclass(frozen=True)
class Field:
    """
    Одно поле в «Свойствах». Из поля struct движка
        [Default(10f)] [Min(0f)] public float Range;
    сборка пишет в data/generated/components.json строку "Range": {"kind": "float", "default": 10, "min": 0},
    а отсюда получается Field(name="Range", kind="float", default=10, min=0).

    @dataclass — Python сам пишет конструктор по списку полей (как record в C#),
    frozen=True — поля после создания не меняются (как init-only свойства).
    """
    name: str
    kind: str                 # float, int, bool, str, vec3, color, enum, header (заголовок), hidden (не показывать)
    default: object
    min: float = -1e6
    max: float = 1e6
    options: tuple = ()
    tip: str = ""             # подсказка
    slider: bool = False      # показать ползунок между min и max
    ramp: str = ""            # под ползунком полоса цветов: "kelvin" — цвет света этой температуры
    when: dict = None         # показывать, только если другие поля равны одному из значений
    unless: dict = None       # наоборот: не показывать, если другие поля равны одному из значений
    locked: bool = False      # видно, но менять нельзя
    keep: bool = False        # …но заполненное показывать всегда: иначе его было бы не убрать
    item: tuple = ()          # у списка (kind list): поля одной строки
    source: str = ""          # у выбора (kind choice): откуда список — core/logic/choices.py
    lines: bool = False       # у текста (kind str): можно в несколько строк — надпись, сообщение, а не имя
    do: str = ""              # у кнопки (kind button): какую команду редактора выполнить (app/remote_*.py), id объекта — ей
    link: str = ""            # у файла на узле «Логики»: ссылка C#, в которую он завернётся (global::PG.TimelineLink)


@dataclass(frozen=True)
class NodeType:
    """Вид узла графа (Shader Graph, VFX Graph, «Логика»): порты входа и выхода с типами и поля на самом узле.
    Все описаны на C# и выписаны сборкой: шейдеры и VFX — PG.LogicGraph/Shader и /Vfx (generated/shader_nodes.json, vfx_nodes.json),
    «Логика» — generated/logic_constructs.json и builtin_nodes.json."""
    name: str
    category: str
    inputs: dict              # имя порта -> тип
    outputs: dict
    fields: tuple
    look: str = ""            # как рисовать: "frame" — рамка-комментарий, "reroute" — точка на проводе (panels/graph/frames.py)


STATELESS = ("header", "button")     # поля без значения: заголовок раздела и кнопка


def _load(name):
    """Прочитать data/<name> как JSON."""
    return json.loads((ROOT / "data" / name).read_text(encoding="utf-8"))


def _field(name, spec):
    """Одна запись JSON → Field. У списка (kind list) поля строки тоже превращаются в Field."""
    if "item" in spec:              # список: у строки свои поля
        spec = {**spec, "item": _fields(spec["item"])}
    if asset_kinds.is_asset(spec["kind"]):      # ссылка на ассет (Field.Asset в C#): выбор файлов этого вида
        spec = {**spec, **asset_kinds.field(spec["kind"])}
    return Field(name, **spec)


def _fields(raw):
    """{имя: описание} из JSON → кортеж Field в том же порядке (порядок полей в «Свойствах»)."""
    return tuple(_field(name, spec) for name, spec in raw.items())


def fields_of(raw):
    """Поля из описания в JSON (для узлов, пришедших из кода проекта: core/logic/project_nodes.py)."""
    return _fields(raw)


def _nodes(filename):
    """Файл узлов графа → {имя узла: NodeType}."""
    return _node_types(_load(filename))


def _node_types(specs):
    """Описания узлов {имя: описание} → {имя узла: NodeType}."""
    nodes = {}
    for name, spec in specs.items():
        inputs = spec.get("in", {})
        outputs = spec.get("out", {})
        fields = _fields(spec.get("fields", {}))
        nodes[name] = NodeType(name, spec["category"], inputs, outputs, fields, spec.get("look", ""))
    return nodes


MESHES = {name: tuple(size) for name, size in _load("generated/meshes.json").items()}     # готовые формы: PG.Rendering/Primitives.cs
# страницы настроек — struct с [SettingsPage] в engine/src/PG.Game/Settings (её 14.12: всё на C#); описание пишет сборка
PAGES = _load("generated/settings.json")
MATERIAL = list(_fields(PAGES["material"]))      # списки, а не кортежи: после пересборки движка перечитываются на месте
MODEL = list(_fields(PAGES["model"]))
SETTINGS = {page.removeprefix("project/"): _fields(raw) for page, raw in PAGES.items() if page.startswith("project/")}      # настройки проекта: страница -> поля
COMPONENT_PRESETS = _load("generated/component_presets.json")      # готовые наборы: [ComponentPreset] в PG.Game/Components/Presets
COMPONENT_NEEDS = _load("generated/component_needs.json")      # что добавляется вместе с компонентом: [RequireComponent]
# встроенные компоненты: struct с [AddComponentMenu] в engine/src (PG.Game/Components — те, что движок читает по именам)
COMPONENTS = {name: _fields(raw) for name, raw in _load("generated/components.json").items()}
COMPONENT_GROUPS = _load("generated/component_groups.json")      # группа в «Добавить компонент»: [AddComponentMenu("render")]
# «Логика» (Blueprint) — вся на C# (её решение 14.12): конструкции (Branch, ForEach, события…) — engine/src/PG.LogicGraph/Constructs,
# остальные узлы — методы с [LogicNode] в PG.Game/Logic/Nodes; описание обоих пишет сборка движка
LOGIC_SPECS = {**_load("generated/logic_constructs.json"), **builtin_nodes.load()}
# настройки файлов, как Import Settings: вид ассета → поля (описаны на C#: struct с [ImportSettings], core/asset_kinds.py)
IMPORTS = {kind: _fields(about["settings"]) for kind, about in asset_kinds.KINDS.items() if "settings" in about}
# узлы Shader Graph и VFX Graph — engine/src/PG.LogicGraph/Shader и /Vfx, по файлу на узел (её решение 14.12: всё на C#)
GRAPHS = {"shader": _nodes("generated/shader_nodes.json"), "vfx": _nodes("generated/vfx_nodes.json"), "logic": _node_types(LOGIC_SPECS)}


def label(name):
    """WalkSpeed -> Walk Speed; anchor_x -> Anchor X."""
    if name.islower():
        return name.replace("_", " ").title()
    return re.sub(r"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ", name)


def visible(field, values):
    """Нужно ли сейчас это поле: угол конуса есть только у прожектора."""
    if field.keep and values.get(field.name, field.default) != field.default:
        return True
    if any(values.get(name) in banned for name, banned in (field.unless or {}).items()):
        return False
    return all(values.get(name) in allowed for name, allowed in (field.when or {}).items())


def defaults(fields):
    """Значения по умолчанию всех полей: так выглядит только что добавленный компонент."""
    return {f.name: deepcopy(f.default) for f in fields if f.kind not in STATELESS}


# провод «Логики» сам переводит тип (её 12.12: «конвертации нет вообще»), как в Blueprint. Как именно — logic_code.CONVERT.
# Типы string, bool, object, color, vector3 есть только у «Логики»: Shader Graph и VFX Graph это не задевает.
CONVERTIBLE = {("float", "string"), ("bool", "string"), ("vector3", "string"), ("object", "string"), ("color", "string"),
               ("bool", "float"), ("float", "bool"), ("string", "float"), ("string", "bool")}


def compatible(source, target):
    """Число можно подключить к вектору, «any» подстраивается; остальные типы должны совпадать."""
    if "wire" in (source, target):                      # перегиб провода, ещё ни к чему не подключённый: принимает любой
        return True
    if "flow" in (source, target):                      # порядок действий (белый провод «Логики») — только к такому же
        return source == target
    if source == "object" and target == "vector3":     # объект туда, где нужно место: берётся его Position
        return True
    if (source, target) in CONVERTIBLE:                 # перевод типа на проводе
        return True
    if source == target:
        return True
    if "any" in (source, target):                       # «any» подстраивается, кроме текстур и частиц
        return not {source, target} & {"texture", "particles"}
    return source == "float" and target in ("vec2", "vec3", "vec4", "vector3")      # число растягивается на вектор


def valid(value, field):
    """Подходит ли значение из файла к полю (тип, длина вектора). Нет — fill() поставит значение по умолчанию."""
    number = isinstance(value, (int, float)) and not isinstance(value, bool)
    if field.kind in ("vec2", "vec3"):
        return isinstance(value, list) and len(value) == int(field.kind[-1]) and all(
            isinstance(n, (int, float)) and not isinstance(n, bool) for n in value)
    if field.kind == "list":
        return isinstance(value, list)
    return number if field.kind == "float" else type(value) is type(field.default)


def fill(values, fields):
    """Недостающие и неправильные значения заменить на значения по умолчанию."""
    result = dict(values) if isinstance(values, dict) else {}
    for f in fields:
        if f.kind not in STATELESS and not valid(result.get(f.name), f):
            result[f.name] = deepcopy(f.default)
    return result


SHADERS = {}                    # файл .pgshader -> поля, которые он отдаёт материалу: узлы с именем
EFFECTS = {}                    # файл .pgvfx -> поля, которые он отдаёт объекту: узлы с именем
SURFACES = {}                   # файл .pgshader -> поля его узла Surface: материал может поменять их у себя
DATA = {}                       # классы файлов .pgdata: имя -> поля
BEHAVIOURS = {}                 # скрипты состояний аниматора из C#-кода проекта: имя класса -> поля
# что умеют вызывать события: компонент -> {метод: что ему нужно}. Object — у любого объекта
BUILT_IN_CALLS = {"Object": {"Destroy": "", "LoadScene": "asset:Scene", "SetLanguage": "str", "PlayVideo": "asset:Video", "Quit": ""}, "Animator": {"SetTrigger": "str", "Play": "int"},
                  "NavAgent": {"ResetPath": ""}, "ParticleSystem": {"Play": "", "Stop": "", "Emit": "int"},
                  "AudioSource": {"Play": "", "Stop": "", "Pause": "", "UnPause": "", "PlayClip": "asset:AudioClip"}}
CALLS = dict(BUILT_IN_CALLS)
_STATE = "state:"
_DATA = "data:"
_CALLS = "calls:"
_METHODS = "methods:"         # полные подписи открытых методов скриптов: для узла CallOn «Логики»
_BUILT_IN = set(COMPONENTS)                 # имена встроенных; меняется только в reload_builtin


# Скрипты проекта не собрались: поля их компонентов — от прошлой удачной сборки, могут быть старыми (её 14.12:
# «SceneLink — поле String в Свойствах», а скрипты просто не собирались). Ставит engine/scripts.py, читают «Свойства».
SCRIPTS = {"broken": False}


def is_project_component(name):
    """Описан в C#-коде проекта, а не встроен в движок."""
    return name in COMPONENTS and name not in _BUILT_IN


def set_project_components(raw):
    """Компоненты из C#-кода проекта; прежние компоненты проекта забываются. Встроенные главнее."""
    try:
        new = {name: _fields(fields) for name, fields in raw.items() if name not in _BUILT_IN and not name.startswith((_STATE, _DATA, _CALLS, _METHODS, "node:", "nodeproblems:", "type:"))}
        data = {name.removeprefix(_DATA): _fields(fields) for name, fields in raw.items() if name.startswith(_DATA)}
        calls = {name.removeprefix(_CALLS): {str(k): str(v) for k, v in methods.items()} for name, methods in raw.items() if name.startswith(_CALLS)}
        states = {name.removeprefix(_STATE): _fields(fields) for name, fields in raw.items() if name.startswith(_STATE)}
    except (AttributeError, TypeError) as error:
        raise ValueError(f"bad component list: {error}") from error
    for name in set(COMPONENTS) - _BUILT_IN:
        del COMPONENTS[name]
    COMPONENTS.update(new)
    CALLS.clear()
    CALLS.update(BUILT_IN_CALLS | calls)
    DATA.clear()
    DATA.update(data)
    BEHAVIOURS.clear()
    BEHAVIOURS.update(states)
    from .logic import ports as logic_ports, project_nodes
    project_nodes.use(raw)                               # методы [LogicNode] — узлы «Логики» этого проекта
    logic_ports.use_scripts({name.removeprefix(_METHODS): methods for name, methods in raw.items() if name.startswith(_METHODS)})
    from .logic import types as logic_types                       # public struct и enum проекта — в списках типов «Логики»
    logic_types.use_code(raw)


def reload_builtin():
    """
    Движок пересобран (app/engine_watch.py): перечитать описания, которые пишет сборка, — встроенные компоненты
    и узлы графов. Так новое поле struct видно в «Свойствах» без перезапуска редактора. Компоненты проекта остаются.
    """
    project = {name: fields for name, fields in COMPONENTS.items() if name not in _BUILT_IN}
    builtin = {name: _fields(raw) for name, raw in _load("generated/components.json").items()}
    COMPONENTS.clear()
    COMPONENTS.update(builtin)
    COMPONENTS.update({name: fields for name, fields in project.items() if name not in builtin})
    _BUILT_IN.clear()
    _BUILT_IN.update(builtin)
    COMPONENT_GROUPS.clear()
    COMPONENT_GROUPS.update(_load("generated/component_groups.json"))
    COMPONENT_NEEDS.clear()
    COMPONENT_NEEDS.update(_load("generated/component_needs.json"))
    LOGIC_SPECS.update(_load("generated/logic_constructs.json"))
    LOGIC_SPECS.update(builtin_nodes.load())
    _reload_pages()
    GRAPHS["logic"].update(_node_types(LOGIC_SPECS))
    for graph in ("shader", "vfx"):
        GRAPHS[graph].clear()
        GRAPHS[graph].update(_nodes(f"generated/{graph}_nodes.json"))


def _reload_pages():
    """Страницы настроек, наборы, готовые формы, виды ассетов — тоже пишет сборка: перечитать на месте (все держат ссылки)."""
    PAGES.clear()
    PAGES.update(_load("generated/settings.json"))
    MATERIAL[:] = _fields(PAGES["material"])
    MODEL[:] = _fields(PAGES["model"])
    SETTINGS.clear()
    SETTINGS.update({page.removeprefix("project/"): _fields(raw) for page, raw in PAGES.items() if page.startswith("project/")})
    COMPONENT_PRESETS.clear()
    COMPONENT_PRESETS.update(_load("generated/component_presets.json"))
    MESHES.clear()
    MESHES.update({name: tuple(size) for name, size in _load("generated/meshes.json").items()})
    asset_kinds.KINDS.clear()
    asset_kinds.KINDS.update(asset_kinds.load())
    IMPORTS.clear()
    IMPORTS.update({kind: _fields(about["settings"]) for kind, about in asset_kinds.KINDS.items() if "settings" in about})


def forget_project_components(names):
    """Скрипт с этими компонентами удалили: до следующей сборки их нет (в «Свойствах» — «скрипт не найден»)."""
    for name in set(names) - _BUILT_IN:
        COMPONENTS.pop(name, None)


def is_missing(name):
    """Компонент есть у объекта, но описания нет: скрипт удалён или ещё не собран."""
    return name not in COMPONENTS


def plain(fields=None):
    """Описание компонентов для C# («Свойства» на новом интерфейсе, PG.Editor/Inspector/Schema.cs): только данные, без классов."""
    def one(f):
        data = {"name": f.name, "kind": f.kind, "default": f.default, "min": f.min, "max": f.max, "options": list(f.options), "slider": f.slider, "tip": f.tip, "do": f.do}
        if f.item:
            data["item"] = [one(i) for i in f.item]        # список: поля одной строки
        for rule in ("when", "unless"):
            if getattr(f, rule):
                data[rule] = {k: list(v) if isinstance(v, (list, tuple)) else [v] for k, v in getattr(f, rule).items()}
        return data
    return {name: [one(f) for f in all_] for name, all_ in (fields or COMPONENTS).items()}
