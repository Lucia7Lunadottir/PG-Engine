"""Свои типы «Логики» (её 11.12, «Логика» до production, пункт 6): перечисления и структуры, как enum и struct в C#.

Тип — файл Logic/Имя.pgtype: {"kind": "enum", "values": ["Idle", "Run"]} или {"kind": "struct", "fields": [{"Name", "Type"}]}.
Собирается в Scripts/Logic/Имя.cs — им можно пользоваться и в своих скриптах. Переменная «Логики» такого типа — поле
компонента: перечисление в «Свойствах» объекта — выпадающий список. Узлы: EnumValue (значение перечисления), Make и
Break (собрать структуру из полей и разобрать обратно), SetMember (поменять одно поле переменной-структуры).

Словари — не файл, а тип переменной «Text→float», «Text→Object»…: ключ — текст, значение — указанного типа
(Dictionary<string, …> в C#). В «Свойствах» их нет: наполняются узлами MapSet, читаются MapGet."""
import json
import re
from pathlib import Path

SUFFIX = ".pgtype"
FOLDER = "Logic"
CODE_FOLDER = "Scripts/Logic"
FORMAT = 1
KINDS = ("enum", "struct")
# какие поля бывают у структуры (и перечисления проекта — тоже)
MEMBER_TYPES = ("float", "bool", "Text", "Vector3", "Color", "Object")
CSHARP = {"float": "float", "bool": "bool", "Text": "string", "Vector3": "Vector3", "Color": "Color", "Object": "ObjectLink"}
# словари: тип переменной → тип значения
MAPS = {f"Text→{t}": t for t in ("float", "bool", "Text", "Vector3", "Object")}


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
        return {"kind": kind, "values": list(dict.fromkeys(clean(v) for v in data.get("values", []) if str(v).strip()))}
    fields = [{"Name": clean(f.get("Name", "")), "Type": f.get("Type", "float")} for f in data.get("fields", []) if isinstance(f, dict)]
    return {"kind": kind, "fields": fields}


def load_from(data):
    """Те же правила, что у файла: чистые имена, без пустых и повторов."""
    if data.get("kind") == "enum":
        return {"kind": "enum", "values": list(dict.fromkeys(clean(v) for v in data.get("values", []) if str(v).strip()))}
    return {"kind": "struct", "fields": [{"Name": clean(f.get("Name", "")), "Type": f.get("Type", "float")} for f in data.get("fields", [])]}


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
    found = {clean(p.stem): load(p) for p in sorted(Path(project).rglob(f"*{SUFFIX}"))} if project else {}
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
            if entry["kind"] == "struct":                    # поля из кода: и int, и вложенные структуры — как есть
                entry["fields"] = [{"Name": f["Name"], "Type": f["Type"]} for f in about.get("fields", [])]
            _code[key.removeprefix("type:")] = {**entry, "code": True, "namespace": about.get("namespace", "")}
    _merge()


def _merge():
    known.clear()
    known.update({**_code, **_files})


def namespaces():
    """Пространства имён типов из кода: их using — в собранном C# графа."""
    return sorted({t["namespace"] for t in known.values() if t.get("code") and t.get("namespace")})


def enums():
    return sorted(n for n, t in known.items() if t["kind"] == "enum")


def structs():
    return sorted(n for n, t in known.items() if t["kind"] == "struct")


def members(name):
    """Поля структуры: [(имя, тип)]."""
    t = known.get(name, {})
    return [(f["Name"], f["Type"]) for f in t.get("fields", [])] if t.get("kind") == "struct" else []


def csharp(kind):
    """Тип C# поля структуры или значения словаря: обычный, перечисление проекта или незнакомый (float)."""
    return CSHARP.get(kind) or ("int" if kind == "int" else clean(kind) if kind in known else "float")


def code(name, data):
    lines = [f"// Собрано из типа «Логики» {name}{SUFFIX} — правь его на вкладке «Логика», а не этот файл.",
             "using System.Numerics;", "using PG;", ""]
    if data["kind"] == "enum":
        return "\n".join([*lines, f"public enum {clean(name)}", "{", *(f"    {v}," for v in data["values"] or ["None"]), "}", ""])
    fields = [f"    public {csharp(f['Type'])} {f['Name']};" for f in data["fields"]]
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
