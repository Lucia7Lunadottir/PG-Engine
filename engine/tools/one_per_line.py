"""
Разнести плотные строки C# «по полю на строку» — как ты сама сделала в ParticleSettings.Read (14.12.2026).

Было:
    Gpu = gpu, Rate = burst ? 0 : rate, RateOverDistance = distance, Burst = count,
Стало:
    Gpu = gpu,
    Rate = burst ? 0 : rate,
    RateOverDistance = distance,
    Burst = count,

Трогает только строки, где ВСЕ части через запятую — присваивания свойству (`Имя = …`): инициализаторы
`new X { … }`, `with { … }`, именованные аргументы атрибутов.

И ещё длинные условия в одну строку:
    if (record.Components.TryGetValue("Terrain", out var land) && lands.GridOf(entity) is { } grid) AddLand(grid, …);
становятся
    if (record.Components.TryGetValue("Terrain", out var land) && lands.GridOf(entity) is { } grid)
        AddLand(grid, …);
(так же `else if`, `foreach`, `for`, `while`). Остальное не меняет.

Безопасность: после правки файл сравнивается с исходным без пробелов и переносов — должны совпасть символ
в символ, то есть изменилась только вёрстка. Не совпало — файл не записывается.

Запуск:
    python3 engine/tools/one_per_line.py engine/src            — показать, сколько строк разнесёт
    python3 engine/tools/one_per_line.py engine/src --write    — разнести
"""
import re
import sys
from pathlib import Path

ASSIGNMENT = re.compile(r"@?[A-Z]\w*\s*=(?![=>])")
LONG = 110          # строка длиннее — разносить даже два поля
MANY = 3            # столько полей и больше — разносить всегда


class LineScanner:
    """Находит запятые верхнего уровня в одной строке C#: вне скобок, строк и символов.

    Возвращает None, если строку лучше не трогать: комментарий в конце, многострочная или raw-строка,
    незакрытая скобка (выражение продолжается на следующей строке).
    """

    def __init__(self, line):
        self.line = line
        self.i = 0
        self.depth = 0
        self.commas = []

    def scan(self):
        if '"""' in self.line or '@"' in self.line:
            return None
        while self.i < len(self.line):
            if not self._step():
                return None
        if self.depth != 0:
            return None
        return self.commas

    def _step(self):
        ch = self.line[self.i]
        if self.line.startswith("//", self.i) or self.line.startswith("/*", self.i):
            return False
        if ch == '"':
            return self._skip_string(interpolated=self.line[self.i - 1:self.i] == "$")
        if ch == "'":
            return self._skip_char()
        if ch in "([{":
            self.depth += 1
        elif ch in ")]}":
            self.depth -= 1
            if self.depth < 0:
                return False
        elif ch == "," and self.depth == 0:
            self.commas.append(self.i)
        self.i += 1
        return True

    def _skip_char(self):
        end = self.line.find("'", self.i + 2 if self.line[self.i + 1:self.i + 2] == "\\" else self.i + 1)
        if end < 0:
            return False
        self.i = end + 1
        return True

    def _skip_string(self, interpolated):
        """Пропустить "…" целиком. В $"…{код}…" внутри фигурных скобок может быть ещё строка — её тоже."""
        self.i += 1
        holes = 0
        while self.i < len(self.line):
            ch = self.line[self.i]
            if ch == "\\":
                self.i += 2
                continue
            if interpolated and ch == "{":
                holes += 1
            elif interpolated and ch == "}" and holes:
                holes -= 1
            elif ch == '"' and holes:
                if not self._skip_string(interpolated=self.line[self.i - 1:self.i] == "$"):
                    return False
                continue
            elif ch == '"':
                self.i += 1
                return True
            self.i += 1
        return False


def split_line(line):
    """Разнесённые строки или None, если строку оставить как есть."""
    commas = LineScanner(line).scan()
    if not commas:
        return None
    indent = line[:len(line) - len(line.lstrip())]
    cuts = [0, *[comma + 1 for comma in commas], len(line)]
    parts = [line[cut:end] for cut, end in zip(cuts, cuts[1:])]
    if parts[-1].strip() == "":
        parts = parts[:-1]                      # строка кончалась запятой
    if not all(ASSIGNMENT.match(part.strip()) for part in parts):
        return None
    if len(parts) < MANY and len(line) <= LONG:
        return None
    return [indent + part.strip() for part in parts]


HEADS = ("if (", "else if (", "foreach (", "for (", "while (")


def split_condition(line):
    """`if (…) действие;` длиннее LONG → две строки, действие с отступом на 4 больше. Иначе None."""
    body = line.lstrip()
    head = next((head_word for head_word in HEADS if body.startswith(head_word)), None)
    if head is None or len(line) <= LONG:
        return None
    indent = line[:len(line) - len(body)]
    scanner = LineScanner(body)
    scanner.i = len(head)
    scanner.depth = 1
    while scanner.depth and scanner.i < len(body):
        if not scanner._step():
            return None
    rest = body[scanner.i:].strip()
    if scanner.depth or not rest.endswith(";") or rest.startswith("{") or LineScanner(rest).scan() is None:
        return None
    return [indent + body[:scanner.i].rstrip(), indent + "    " + rest]


def squeeze(text):
    return re.sub(r"\s+", "", text)


def rewrite(text):
    """(новый текст, сколько строк разнесено)."""
    out = []
    split = 0
    for line in text.split("\n"):
        pieces = split_line(line) or split_condition(line)
        if pieces is None:
            out.append(line)
        else:
            out.extend(pieces)
            split += 1
    new = "\n".join(out)
    if squeeze(new) != squeeze(text):
        raise ValueError("изменилось не только расположение строк")
    return new, split


def main(args):
    root = Path(args[0])
    write = "--write" in args
    total = 0
    for path in sorted(root.rglob("*.cs")):
        if {"obj", "bin"} & set(path.parts):
            continue
        text = path.read_text(encoding="utf-8")
        if '"""' in text or '@"' in text:
            continue                            # многострочные строки: «if (» внутри них — текст, а не код
        new, split = rewrite(text)
        if split:
            total += split
            print(f"{split:4}  {path}")
            if write:
                path.write_text(new, encoding="utf-8")
    print(f"всего строк: {total}" + ("" if write else "  (ничего не записано: добавь --write)"))


if __name__ == "__main__":
    main(sys.argv[1:])
