"""Ошибка сборки в C#, собранном из «Логики», — к узлу графа (её 11.12, «Логика» до production, пункт 1).

Сборщик ставит в конце строк метку «// @номер узла» (logic_code.LogicGraph.hit, поля переменных). Ошибка C# называет файл
и строку; здесь по ним находим граф (из шапки файла) и узел: метка на этой строке, иначе ближайшая выше в том же методе,
а для заголовка метода — первая ниже."""
import re

MARK = re.compile(r"// @(\S+)\s*$")
SOURCE = re.compile(r"^// Собрано из графа «Логика» (\S+\.pglogic)")
HEADER = re.compile(r"^    (public |private |static )*[\w<>\[\]]+ \w+\(")
PROBLEM = re.compile(r"^(?P<file>.+?\.cs):(?P<line>\d+)\s+(?P<text>.+)$")


def source_of(text):
    """Какой граф собран в этот файл: «Logic/Door.pglogic»; None — файл не из «Логики»."""
    first = text.splitlines()[0] if text else ""
    match = SOURCE.match(first)
    return match.group(1) if match else None


def node_at(text, line):
    """Номер узла для строки line (с 1); None — не нашли."""
    lines = text.splitlines()
    if not 1 <= line <= len(lines):
        return None
    at = line - 1
    if match := MARK.search(lines[at]):
        return match.group(1)
    step = 1 if HEADER.match(lines[at]) else -1         # заголовок метода — его узел ниже, иначе — выше
    for index in range(at + step, len(lines) if step > 0 else -1, step):
        if match := MARK.search(lines[index]):
            return match.group(1)
        if step < 0 and HEADER.match(lines[index]):
            break
    return None


def parse(problem):
    """«Scripts/Logic/Door.cs:12  текст (CS0103)» → (файл, строка, текст); None — не такая строка."""
    match = PROBLEM.match(problem.strip())
    return (match.group("file"), int(match.group("line")), match.group("text").strip()) if match else None
