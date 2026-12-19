"""Свои типы «Логики» (её 11.12, «Логика» до production, пункт 6): перечисления и структуры, как enum и struct в C#.

Тип — файл Logic/Имя.pgtype: {"kind": "enum", "values": ["Idle", "Run"]} или {"kind": "struct", "fields": [{"Name", "Type"}]}.
Собирается в Scripts/Logic/Имя.cs — им можно пользоваться и в своих скриптах. Переменная «Логики» такого типа — поле
компонента: перечисление в «Свойствах» объекта — выпадающий список. Узлы: EnumValue (значение перечисления), Make и
Break (собрать структуру из полей и разобрать обратно), SetMember (поменять одно поле переменной-структуры).

Данные (её 19.12: «сделать pgdata через логику») — {"kind": "data", "fields": [...]}: собирается в класс GameData, файлы
.pgdata этого класса создают в «Проекте» (правая кнопка → Новые данные). Переменная такого типа — ссылка на файл
(DataLink в C#, в «Свойствах» — выбор файла), узел Split читает его поля.

Словари — не файл, а тип переменной «Text→float», «Text→Object»…: ключ — текст, значение — указанного типа
(Dictionary<string, …> в C#). В «Свойствах» их нет: наполняются узлами MapSet, читаются MapGet."""
import json
import re
from pathlib import Path

SUFFIX = ".pgtype"
FOLDER = "Logic"
CODE_FOLDER = "Scripts/Logic"
FORMAT = 1
KINDS = ("enum", "struct", "data")
HAS_FIELDS = ("struct", "data")
# какие поля бывают у структуры (и перечисления проекта — тоже)
MEMBER_TYPES = ("float", "bool", "Text", "Vector3", "Color", "Object")
CSHARP = {"float": "float", "bool": "bool", "Text": "string", "Vector3": "Vector3", "Color": "Color", "Object": "ObjectLink"}
# у данных ещё целые числа, префабы и списки: «что выпадает с орка» — Prefab[]
DATA_MEMBER_TYPES = ("float", "int", "bool", "Text", "Vector3", "Color", "Prefab", "float[]", "Text[]", "Prefab[]")
CSHARP.update({"int": "int", "Prefab": "PrefabLink", "float[]": "float[]", "Text[]": "string[]", "Prefab[]": "PrefabLink[]"})
STARTS = {"Text": ' = ""', "float[]": " = []", "Text[]": " = []", "Prefab[]": " = []"}       # у класса данных: не null
# словари: тип переменной → тип значения
MAPS = {f"Text→{type_name}": type_name for type_name in ("float", "bool", "Text", "Vector3", "Object")}


def clean(text, fallback="Value"):
    """Имя для C#: буквы, цифры, _; не с цифры."""
    name = re.sub(r"\W", "", str(text)) or fallback
    return name if not name[0].isdigit() else f"_{name}"


def load(path):
    """Тип из файла; испорченный — пустое перечисление, а не падение."""
    try:
        data = json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        data = {}
    data = data if isinstance(data, dict) else {}
    kind = data.get("kind") if data.get("kind") in KINDS else "enum"
    if kind == "enum":
        return {"kind": kind, "values": list(dict.fromkeys(clean(value) for value in data.get("values", []) if str(value).strip()))}
    fields = [{"Name": clean(field.get("Name", "")), "Type": field.get("Type", "float")} for field in data.get("fields", []) if isinstance(field, dict)]
    return {"kind": kind, "fields": fields}


def load_from(data):
    """Те же правила, что у файла: чистые имена, без пустых и повторов."""
    if data.get("kind") == "enum":
        return {"kind": "enum", "values": list(dict.fromkeys(clean(value) for value in data.get("values", []) if str(value).strip()))}
    kind = data.get("kind") if data.get("kind") in HAS_FIELDS else "struct"
    return {"kind": kind, "fields": [{"Name": clean(field.get("Name", "")), "Type": field.get("Type", "float")} for field in data.get("fields", [])]}


def save(path, data):
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps({"format": FORMAT, **data}, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")


# Последние прочитанные типы проекта: по ним узлы Make/Break знают свои кружки, а сборщик — тип C# переменной.
# Вместе: «Свои типы» (.pgtype) и структуры/перечисления из C#-скриптов проекта (from_code, после сборки скриптов).
known = {}
_files = {}
_code = {}


def all_in(project):
    """Свои типы из файлов .pgtype (их правят на панели «Свои типы»); типы из кода остаются."""
    found = {clean(path.stem): load(path) for path in sorted(Path(project).rglob(f"*{SUFFIX}"))} if project else {}
    _files.clear()
    _files.update(found)
    _merge()
    return found


def use_code(raw):
    """Сборка скриптов рассказала о public struct и public enum проекта (её 12.12: «а я что, другие штуки из кода не
    смогу использовать?»). Тип с тем же именем из .pgtype главнее: «Логика» сама собирает его в C#."""
    _code.clear()
    for key, about in raw.items():
        if key.startswith("type:"):
            entry = load_from(about)
            if entry["kind"] in HAS_FIELDS:                  # поля из кода: и int, и вложенные структуры — как есть
                entry["fields"] = [{"Name": field["Name"], "Type": field["Type"]} for field in about.get("fields", [])]
            _code[key.removeprefix("type:")] = {**entry, "code": True, "namespace": about.get("namespace", "")}
    _merge()


def _merge():
    known.clear()
    known.update({**_code, **_files})


def namespaces():
    """Пространства имён типов из кода: их using — в собранном C# графа."""
    return sorted({type_info["namespace"] for type_info in known.values() if type_info.get("code") and type_info.get("namespace")})


def enums():
    return sorted(key for key, value in known.items() if value["kind"] == "enum")


def structs():
    return sorted(key for key, value in known.items() if value["kind"] == "struct")


def datas():
    """Классы данных .pgdata: свои (вид data) и GameData из скриптов проекта."""
    return sorted(key for key, value in known.items() if value["kind"] == "data")


def is_data(name):
    return known.get(name, {}).get("kind") == "data"


def members(name):
    """Поля структуры или данных: [(имя, тип)]."""
    type_info = known.get(name, {})
    return [(field["Name"], field["Type"]) for field in type_info.get("fields", [])] if type_info.get("kind") in HAS_FIELDS else []


def csharp(kind):
    """Тип C# поля или значения словаря: обычный, данные (ссылка на файл), свой тип проекта или незнакомый (float)."""
    if kind in CSHARP:
        return CSHARP[kind]
    if is_data(kind):
        return f"DataLink<{clean(kind)}>"
    return clean(kind) if kind in known else "float"


def code(name, data):
    lines = [f"// Собрано из типа «Логики» {name}{SUFFIX} — правь его на вкладке «Логика», а не этот файл.",
             "using System.Numerics;", "using PG;", ""]
    if data["kind"] == "enum":
        return "\n".join([*lines, f"public enum {clean(name)}", "{", *(f"    {value}," for value in data["values"] or ["None"]), "}", ""])
    if data["kind"] == "data":                  # класс файла .pgdata: один файл — один экземпляр на всю игру
        fields = [f"    public {csharp(field['Type'])} {field['Name']}{STARTS.get(field['Type'], '')};" for field in data["fields"]]
        return "\n".join([*lines, f"public sealed class {clean(name)} : GameData", "{", *fields, "}", ""])
    fields = [f"    public {csharp(field['Type'])} {field['Name']};" for field in data["fields"]]
    return "\n".join([*lines, f"public struct {clean(name)}", "{", *fields, "}", ""])


def compile_all(project):
    """Каждый тип → Scripts/Logic/Имя.cs. Возвращает собранные пути."""
    written = []
    for name, data in all_in(project).items():
        path = Path(project) / CODE_FOLDER / f"{name}.cs"
        path.parent.mkdir(parents=True, exist_ok=True)
        text = code(name, data)
        if not path.exists() or path.read_text(encoding="utf-8") != text:
            path.write_text(text, encoding="utf-8")
        written.append(path)
    return written
