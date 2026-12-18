"""Правила для полей и проводов: подпись поля, видно ли оно сейчас, значения по умолчанию, подходит ли значение из файла,
можно ли соединить два кружка графа. Описание самих полей (какие есть у компонента) — в schema.py; все имена отсюда
доступны и как schema.label, schema.fill… — так их зовёт остальной редактор."""
from copy import deepcopy
import re

STATELESS = ("header", "button")     # поля без значения: заголовок раздела и кнопка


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
    return {field.name: deepcopy(field.default) for field in fields if field.kind not in STATELESS}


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
            isinstance(number, (int, float)) and not isinstance(number, bool) for number in value)
    if field.kind == "list":
        return isinstance(value, list)
    if field.kind == "json":                            # свои данные компонента (ButtonLooks.States, Image.SpriteRect): любой JSON
        return value is not None
    return number if field.kind == "float" else type(value) is type(field.default)


def fill(values, fields):
    """Недостающие и неправильные значения заменить на значения по умолчанию."""
    result = dict(values) if isinstance(values, dict) else {}
    for field in fields:
        if field.kind not in STATELESS and not valid(result.get(field.name), field):
            result[field.name] = deepcopy(field.default)
    return result
