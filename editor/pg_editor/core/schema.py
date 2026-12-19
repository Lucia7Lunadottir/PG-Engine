"""Описание данных: какие бывают компоненты, элементы UI и узлы графов.

Встроенные компоненты описаны на C# — struct с [AddComponentMenu] в движке (её решение 14.12); сборка движка
пишет их поля в data/generated/components.json, этот файл руками не правят. Узлы «Логики» — тоже на C#
(core/logic/builtin_nodes.py), как и узлы шейдеров и VFX и настройки проекта: всё описание пишет сборка движка в
data/generated. Правила для полей (подпись, значения по умолчанию, совместимость проводов) — в field_rules.py.
"""
from dataclasses import dataclass
import json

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
    Все описаны на C# и выписаны сборкой: шейдеры и VFX — виды графов на общем API (PG.Game/Graphs/Shader и /Vfx, generated/graph_kinds.json),
    «Логика» — конструкции там же (PG.Game/Graphs/Logic), узлы-методы — builtin_nodes.json."""
    name: str
    category: str
    inputs: dict              # имя порта -> тип
    outputs: dict
    fields: tuple
    look: str = ""            # как рисовать: "frame" — рамка-комментарий, "reroute" — точка на проводе (окно графа: engine/src/PG.Editor/Graphs/GraphShapes.cs)
    title: str = ""           # заголовок на поле, если он не имя узла (свои виды графов: [Node("Реплика")])
    tip: str = ""             # подсказка из кода ([Node(Tip = "…")])
    many: tuple = ()          # выходы, из которых можно много проводов ([Output(Many = true)]): у состояния несколько переходов
    label: tuple = ()         # поля, чьи значения видны в заголовке ([Node(Label = …)]): «Not SeesTarget · Переход»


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


def load_generated(name):
    """Описание, которое пишет сборка движка: data/generated/<name>."""
    return _load(f"generated/{name}")


def node_types(specs):
    """Описания узлов {имя: описание} → {имя узла: NodeType} (свои виды графов: core/graph_kinds.py)."""
    return _node_types(specs)


def fields_of(raw):
    """Поля из описания в JSON (для узлов, пришедших из кода проекта: core/logic/project_nodes.py)."""
    return _fields(raw)


def _node_types(specs):
    """Описания узлов {имя: описание} → {имя узла: NodeType}."""
    nodes = {}
    for name, spec in specs.items():
        inputs = spec.get("in", {})
        outputs = spec.get("out", {})
        fields = _fields(spec.get("fields", {}))
        nodes[name] = NodeType(name, spec["category"], inputs, outputs, fields, spec.get("look", ""), spec.get("title", ""), spec.get("tip", ""),
                               tuple(spec.get("many", ())), tuple(spec.get("label", ())))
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


def _logic_constructs():
    """Конструкции «Логики» (Branch, ForEach, события…) — вид графа LogicNodeGraph на общем API (engine/src/PG.Game/Graphs/Logic),
    описание — в generated/graph_kinds.json. Описание как есть: код узла (code, expr, outs…) читает сборщик «Логики»."""
    return _load("generated/graph_kinds.json")["LogicNodeGraph"]["nodes"]


# «Логика» (Blueprint) — вся на C# (её решение 14.12): конструкции — _logic_constructs(), остальные узлы — методы с [LogicNode]
# в PG.Game/Logic/Nodes; описание обоих пишет сборка движка
LOGIC_SPECS = {**_logic_constructs(), **builtin_nodes.load()}
# настройки файлов, как Import Settings: вид ассета → поля (описаны на C#: struct с [ImportSettings], core/asset_kinds.py)
IMPORTS = {kind: _fields(about["settings"]) for kind, about in asset_kinds.KINDS.items() if "settings" in about}
# узлы Shader Graph и VFX Graph — виды графов на общем API (core/graph_kinds.py: engine/src/PG.Game/Graphs/Shader и /Vfx),
# по файлу на узел (её решение 14.12: всё на C#)
# свои виды графов ([GraphKind] на C#, core/graph_kinds.py): узлы всех видов в одном разделе "graph", имя — «Вид.Узел»
GRAPHS = {"shader": {}, "vfx": {}, "logic": _node_types(LOGIC_SPECS), "graph": {}, "animator": {}}


from .field_rules import CONVERTIBLE, STATELESS, compatible, defaults, fill, label, valid, visible  # noqa: E402,F401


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
        new = {name: _fields(fields) for name, fields in raw.items() if name not in _BUILT_IN and not name.startswith((_STATE, _DATA, _CALLS, _METHODS, "node:", "nodeproblems:", "type:", "graph:"))}
        data = {name.removeprefix(_DATA): _fields(fields) for name, fields in raw.items() if name.startswith(_DATA)}
        calls = {name.removeprefix(_CALLS): {str(key): str(value) for key, value in methods.items()} for name, methods in raw.items() if name.startswith(_CALLS)}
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
    from . import graph_kinds                            # [GraphKind] проекта — свои виды графов
    graph_kinds.use({name.removeprefix("graph:"): about for name, about in raw.items() if name.startswith("graph:")}, built_in=False)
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
    LOGIC_SPECS.update(_logic_constructs())
    LOGIC_SPECS.update(builtin_nodes.load())
    _reload_pages()
    GRAPHS["logic"].update(_node_types(LOGIC_SPECS))
    from . import graph_kinds                   # Shader Graph, VFX Graph и свои виды — из одного описания видов графов
    graph_kinds.use(_load("generated/graph_kinds.json"), built_in=True)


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
    def one(field):
        data = {"name": field.name, "kind": field.kind, "default": field.default, "min": field.min, "max": field.max, "options": list(field.options), "slider": field.slider, "tip": field.tip, "do": field.do}
        if field.item:
            data["item"] = [one(item_field) for item_field in field.item]        # список: поля одной строки
        for rule in ("when", "unless"):
            if getattr(field, rule):
                data[rule] = {key: list(value) if isinstance(value, (list, tuple)) else [value] for key, value in getattr(field, rule).items()}
        return data
    return {name: [one(field) for field in all_] for name, all_ in (fields or COMPONENTS).items()}


# встроенные виды графов на общем API (Shader Graph…) кладут свои узлы в GRAPHS — сразу, кто бы ни читал схему
from . import graph_kinds  # noqa: E402,F401
