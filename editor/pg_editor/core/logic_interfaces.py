"""Интерфейсы «Логики» — как интерфейсы C# (в Unreal это Blueprint Interface). Её 10.12: «и как C# интерфейсы».

Интерфейс — файл Logic/Имя.pginterface: только список методов (имя и какое одно значение принимает), без тела.
Логика с узлом Implements обещает их все: собирается в `public partial struct Door : IComponent, IInteractable`, а
методы, которых она не нарисовала, остаются пустыми. Кто вызывает — узел SendMessage: «объекту — Interact»;
ответят все его компоненты с этим интерфейсом, остальные промолчат (ObjectLink.Send в движке).

Сам интерфейс собирается в обычный C#-интерфейс Scripts/Logic/Имя.cs — его можно реализовать и в своём скрипте."""
import json
from pathlib import Path

from .logic_code import name_of

SUFFIX, FOLDER, CODE_FOLDER, FORMAT = ".pginterface", "Logic", "Scripts/Logic", 1
TAKES = ("none", "float", "bool", "Text", "Object")
CSHARP = {"none": "", "float": "float", "bool": "bool", "Text": "string", "Object": "ObjectLink"}


def head(name, takes):
    """Заголовок метода — один для интерфейса, логики и её пустых заглушек."""
    kind = CSHARP.get(takes, "")
    return f"void {name_of(name)}(ObjectLink self{f', {kind} value' if kind else ''})"


def load(path):
    """Методы файла: [{"Name", "Takes"}]. Испорченный файл — пустой список, а не падение."""
    try:
        data = json.loads(Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return []
    rows = data.get("methods", []) if isinstance(data, dict) else []
    return [{"Name": str(r.get("Name", "")), "Takes": r.get("Takes", "none") if r.get("Takes") in TAKES else "none"}
            for r in rows if isinstance(r, dict) and r.get("Name")]


def save(path, methods):
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps({"format": FORMAT, "methods": methods}, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")


# Последние прочитанные интерфейсы проекта: по ним узел Method, обещанный интерфейсу, знает свои кружки
# (core/logic_ports.py). Обновляется при каждом all_in — открыли проект, поправили интерфейс, собрали логику.
known = {}


def all_in(project):
    """Все интерфейсы проекта: имя → методы."""
    found = {name_of(p.stem): load(p) for p in sorted(Path(project).rglob(f"*{SUFFIX}"))} if project else {}
    known.clear()
    known.update(found)
    return found


def promised(items, node):
    """Что обещает узел Implements: [(метод, нарисован ли узлом Method в том же графе)] (её 12.12: «Implements не имеет
    ни одного порта и названия» — по узлу не было видно, что делать дальше)."""
    face = node.get("values", {}).get("Interface", "")
    drawn = {v.get("values", {}).get("Name", "") for v in items.values()
             if v.get("type") == "Method" and v.get("file", "") == node.get("file", "")}
    return [(m["Name"], m["Name"] in drawn) for m in known.get(name_of(face), [])]


def code(name, methods):
    lines = [f"// Собрано из интерфейса «Логики» {name}{SUFFIX} — правь его на вкладке «Логика», а не этот файл.",
             "using PG;", "", f"public interface {name_of(name)}", "{"]
    lines += [f"    {head(m['Name'], m['Takes'])};" for m in methods]
    return "\n".join([*lines, "}", ""])


def compile_all(project):
    """Каждый интерфейс → Scripts/Logic/Имя.cs. Возвращает собранные пути."""
    written = []
    for name, methods in all_in(project).items():
        path = Path(project) / CODE_FOLDER / f"{name}.cs"
        path.parent.mkdir(parents=True, exist_ok=True)
        text = code(name, methods)
        if not path.exists() or path.read_text(encoding="utf-8") != text:
            path.write_text(text, encoding="utf-8")
        written.append(path)
    return written
