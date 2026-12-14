"""Текстовые файлы Unity: префабы, сцены, материалы. Понимает только тот YAML, который пишет сама Unity."""
from pathlib import Path
import re

DOCUMENT = re.compile(r"^--- !u!(\d+) &(-?\d+)[^\n]*\n[^\n]*\n", re.M)


def _inline(text):
    """«{fileID: 1, guid: abc}» -> словарь; остальное — строкой."""
    text = text.strip()
    if text.startswith("{") and text.endswith("}"):
        pairs = (p.split(":", 1) for p in text[1:-1].split(",") if ":" in p)
        return {k.strip(): v.strip() for k, v in pairs}
    if text.startswith('"') and text.endswith('"') and len(text) > 1:
        return _quoted(text[1:-1])
    if text.startswith("'") and text.endswith("'") and len(text) > 1:
        return text[1:-1].replace("''", "'")
    return [] if text == "[]" else text.strip("'\"")


ESCAPES = {"n": "\n", "t": "\t", "r": "\r", '"': '"', "\\": "\\", "/": "/", "0": "\0", " ": " "}


def _quoted(body):
    """Строка в двойных кавычках: \\n, \\u0410 и прочие."""
    return re.sub(r"\\(u[0-9A-Fa-f]{4}|.)", lambda m: chr(int(m[1][1:], 16)) if m[1][0] == "u" and len(m[1]) == 5 else ESCAPES.get(m[1], m[1]), body)


def _joined(lines):
    """Unity переносит длинное значение на следующие строки, глубже отступом: склеить обратно.
    В кавычках перенос — пробел, пустая строка — перевод строки, как в YAML."""
    result = []
    n = 0
    while n < len(lines):
        line = lines[n]
        indent = len(line) - len(line.lstrip(" "))
        body = line[indent:]
        while body.startswith("- "):            # у ключа в элементе списка отступ дальше на «- »
            indent, body = indent + 2, body[2:]
        key, colon, value = body.partition(":")
        value = value.strip()
        n += 1
        if colon and value and not body.startswith("{"):
            parts = [line]
            while n < len(lines) and lines[n].strip() and len(lines[n]) - len(lines[n].lstrip(" ")) > indent or n < len(lines) and not lines[n].strip() and value.startswith(('"', "'")) and _open(" ".join(parts)):
                parts.append("\n" if not lines[n].strip() else lines[n].strip())
                n += 1
            line = parts[0] + "".join((" " + p if p != "\n" else "\\n") if not parts[0].rstrip().endswith("\\") else p for p in parts[1:])
        result.append(line)
    return result


def _open(text):
    """Кавычка или скобка значения ещё не закрыта."""
    value = text.partition(":")[2].strip()
    if value.startswith('"'):
        return len(re.findall(r'(?<!\\)"', value)) % 2 == 1
    return value.startswith("'") and value.count("'") % 2 == 1


def _rows(text):
    """(отступ, начало элемента списка, ключ или None, значение)."""
    for line in _joined(text.splitlines()):
        indent = len(line) - len(line.lstrip(" "))
        body = line[indent:]
        item = body.startswith("- ")
        while body.startswith("- "):
            indent, body = indent + 2, body[2:]
        key, colon, value = body.partition(":")
        if colon and (not value or value[0] == " ") and not body.startswith("{"):
            yield indent, item, key, value.strip()
        elif body:
            yield indent, item, None, body


def parse(text):
    """Одна запись Unity: словари, списки и строки."""
    rows = list(_rows(text))

    def block(at, indent):
        """Значение, начинающееся со строки at с этим отступом. Возвращает (значение, следующая строка)."""
        if rows[at][1]:
            result = []
            while at < len(rows) and rows[at][0] == indent and rows[at][1]:
                value, at = (_inline(rows[at][3]), at + 1) if rows[at][2] is None else mapping(at, indent)
                result.append(value)
            return result, at
        return mapping(at, indent)

    def mapping(at, indent):
        result = {}
        first = True
        while at < len(rows) and rows[at][0] == indent and (first or not rows[at][1]) and rows[at][2] is not None:
            _i, _item, key, value = rows[at]
            at, first = at + 1, False
            if value:
                result[key] = _inline(value)
            elif at < len(rows) and (rows[at][0] > indent or rows[at][0] == indent + 2 and rows[at][1]):
                result[key], at = block(at, rows[at][0])
            else:
                result[key] = ""
            while at < len(rows) and rows[at][0] > indent and not (rows[at][1] and rows[at][0] == indent):
                at += 1             # продолжение длинной строки
        return result, at
    return block(0, rows[0][0])[0] if rows else {}


def documents(text, kinds=()):
    """{номер: (вид, запись)}; kinds — только эти виды, остальные не разбираются."""
    marks = list(DOCUMENT.finditer(text))
    result = {}
    for n, mark in enumerate(marks):
        if not kinds or mark[1] in kinds:
            end = marks[n + 1].start() if n + 1 < len(marks) else len(text)
            result[mark[2]] = mark[1], parse(text[mark.end():end])
    return result


def number(value, default=0.0):
    try:
        return float(value)
    except (TypeError, ValueError):
        return default


def vector(value, names="xyz", default=0.0):
    value = value if isinstance(value, dict) else {}
    return [number(value.get(n), default) for n in names]


def link(value):
    """(номер записи, номер файла) из ссылки; нет — ('0', '')."""
    return (value.get("fileID", "0"), value.get("guid", "")) if isinstance(value, dict) else ("0", "")


class Library:
    """Файлы проекта Unity по их номерам (guid). Список строится один раз и помнится."""
    _known = {}

    def __init__(self, root):
        self.root = Path(root)

    @classmethod
    def around(cls, path):
        """Проект Unity, в котором лежит файл: ближайшая папка Assets над ним. None — такой нет."""
        for folder in Path(path).resolve().parents:
            if folder.name == "Assets":
                return cls._known.setdefault(folder, cls(folder))
        return None

    def find(self, guid):
        if not hasattr(self, "files"):
            self.files = dict(self._scan())
        return self.files.get(guid)

    def _scan(self):
        for meta in self.root.rglob("*.meta"):
            if meta.with_suffix("").suffix.lower() in (".mat", ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".tif", ".tiff", ".psd"):
                try:
                    with open(meta, encoding="utf-8", errors="replace") as f:
                        found = re.search(r"^guid: (\w+)", f.read(200), re.M)
                except OSError:
                    continue
                if found:
                    yield found[1], meta.with_suffix("")
