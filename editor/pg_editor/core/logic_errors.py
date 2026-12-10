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
    m = SOURCE.match(first)
    return m.group(1) if m else None


def node_at(text, line):
    """Номер узла для строки line (с 1); None — не нашли."""
    lines = text.splitlines()
    if not 1 <= line <= len(lines):
        return None
    at = line - 1
    if m := MARK.search(lines[at]):
        return m.group(1)
    step = 1 if HEADER.match(lines[at]) else -1         # заголовок метода — его узел ниже, иначе — выше
    for i in range(at + step, len(lines) if step > 0 else -1, step):
        if m := MARK.search(lines[i]):
            return m.group(1)
        if step < 0 and HEADER.match(lines[i]):
            break
    return None


def parse(problem):
    """«Scripts/Logic/Door.cs:12  текст (CS0103)» → (файл, строка, текст); None — не такая строка."""
    m = PROBLEM.match(problem.strip())
    return (m.group("file"), int(m.group("line")), m.group("text").strip()) if m else None
