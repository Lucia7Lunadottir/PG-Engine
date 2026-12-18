"""«Scripting API», как у docs.unity: публичные типы движка и их комментарии /// из исходников C#.

Разбираем текст, а не собранную сборку: так сайт строится без .NET и видит комментарии на русском как есть.
Хватает простого разбора по строкам, потому что код движка написан в одном стиле: одно объявление — одна строка,
`namespace X;` в начале файла, комментарий `///` прямо над объявлением. Что не узнали — пропускаем, а не ломаемся."""
import html
import re
from dataclasses import dataclass, field
from pathlib import Path

TYPE = re.compile(r"^\s*public\s+((?:static|sealed|abstract|readonly|partial|ref|unsafe|new)\s+)*"
                  r"(class|struct|interface|enum|record\s+struct|record\s+class|record)\s+(\w+)")
MEMBER = re.compile(r"^\s*public\s+")
KINDS = {"field": "Поля", "property": "Свойства", "constructor": "Конструкторы", "method": "Методы",
         "event": "События", "value": "Значения", "static": "Статические методы"}
ORDER = ("value", "field", "property", "constructor", "static", "method", "event")


@dataclass
class Member:
    name: str
    kind: str
    signature: str
    summary: str


@dataclass
class ApiType:
    name: str
    space: str
    kind: str
    summary: str
    source: str
    members: list = field(default_factory=list)

    @property
    def full(self):
        return f"{self.space}.{self.name}" if self.space else self.name

    @property
    def slug(self):
        return self.full.replace(".", "-")


def clean(lines):
    """Текст комментария ///: без тегов; <c>код</c> → `код`, <see cref="X"/> → X."""
    text = " ".join(line.strip().removeprefix("///").strip() for line in lines)
    text = re.sub(r"<see\s+cref=\"(?:[A-Z]:)?([^\"]+)\"\s*/>", r"`\1`", text)
    text = re.sub(r"<(?:c|code)>(.*?)</(?:c|code)>", r"`\1`", text)
    text = re.sub(r"<param name=\"(\w+)\">", r" \1 — ", text)
    text = re.sub(r"</?\w+[^>]*>", " ", text)
    return html.unescape(re.sub(r"\s+", " ", text)).strip()


def braces(line):
    """Насколько строка меняет глубину скобок (строки и комментарии не считаем)."""
    line = re.sub(r'"(?:\\.|[^"\\])*"', '""', line.split("//")[0])
    line = re.sub(r"'(?:\\.|[^'\\])'", "''", line)
    return line.count("{") - line.count("}")


def member_of(line, type_name):
    """(имя, вид, подпись) публичного члена или None."""
    text = line.strip()
    head = re.split(r"\s*(?:=>|\{|;$)", text, maxsplit=1)[0].strip()
    if not head or head.startswith(("public class", "public struct", "public enum", "public interface", "public record")):
        return None
    if " event " in f" {head} ":
        return head.split()[-1], "event", head
    if "(" in head:
        before = head.split("(")[0].split()
        name = before[-1] if before else ""
        if name == type_name:
            return name, "constructor", head
        if name in ("operator", "implicit", "explicit") or "operator" in before:
            return None
        return re.sub(r"<.*", "", name), "static" if "static" in before else "method", head
    head = head.split("=")[0].strip().rstrip(";")
    if " this[" in head:
        return "this[]", "property", head
    words = head.split()
    if len(words) < 3:
        return None
    is_property = re.search(r"\{\s*(get|set|init)", text) or ("=>" in text and "(" not in text.split("=>")[0])
    names = [part.strip() for part in head.split(words[-2])[-1].split(",")] if "," in head else [words[-1]]
    return ", ".join(names), "property" if is_property else "field", head


def enum_values(line):
    text = line.split("//")[0].strip().rstrip(",")
    return [part.split("=")[0].strip() for part in text.split(",") if re.fullmatch(r"\w+(\s*=.*)?", part.strip())]


class ApiReader:
    """Все публичные типы из папок исходников. types — {полное имя: ApiType}; partial-части сливаются."""

    def __init__(self, root, folders):
        self.root, self.types = Path(root), {}
        for folder in folders:
            for path in sorted((self.root / folder).rglob("*.cs")):
                if not ({"obj", "bin"} & set(path.parts)):
                    self._read(path)

    def _read(self, path):
        space, doc, depth = "", [], 0
        stack = []                # [тип, глубина до его «{», открылся ли]
        for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
            stripped = line.strip()
            if match := re.match(r"namespace\s+([\w.]+)\s*;", stripped):
                space = match.group(1)
            if stripped.startswith("///"):
                doc.append(stripped)
                continue
            if stripped.startswith("[") and stripped.endswith("]"):      # атрибут между /// и объявлением
                continue
            owner = stack[-1][0] if stack and stack[-1][2] and depth == stack[-1][1] + 1 else None
            if match := TYPE.match(line):
                self._type(match, line, space, owner, doc, path, stack, depth)
            elif owner and owner.kind == "enum" and stripped and not stripped.startswith(("{", "}", "//")):
                owner.members += [Member(enum_value, "value", enum_value, clean(doc)) for enum_value in enum_values(stripped)]
            elif owner and MEMBER.match(line):
                if found := member_of(line, owner.name.split(".")[-1]):
                    owner.members.append(Member(*found, clean(doc)))
            depth += braces(line)
            if stack and depth > stack[-1][1]:
                stack[-1][2] = True
            while stack and stack[-1][2] and depth <= stack[-1][1]:
                stack.pop()
            doc = []

    def _type(self, match, line, space, owner, doc, path, stack, depth):
        kind = re.sub(r"\s+", " ", match.group(2))
        name = (owner.name + "." if owner else "") + match.group(3)
        found = self.types.get(f"{space}.{name}")
        if found is None:
            found = self.types[f"{space}.{name}"] = ApiType(name, space, kind, clean(doc), self._rel(path))
        elif doc and not found.summary:
            found.summary = clean(doc)
        self._inline_record(found, line)
        if not line.split("//")[0].rstrip().endswith(";"):          # есть тело (быть может, со следующей строки)
            stack.append([found, depth, False])

    def _inline_record(self, api_type, line):
        """record struct Contact(ObjectLink Other, …) — параметры записи становятся свойствами."""
        if "record" in api_type.kind and "(" in line:
            inside = line.split("(", 1)[1].rsplit(")", 1)[0]
            for part in [text.strip() for text in inside.split(",") if text.strip()]:
                words = part.split("=")[0].split()
                if len(words) >= 2 and words[-1][0].isupper():
                    api_type.members.append(Member(words[-1], "property", part.split("=")[0].strip(), ""))

    def _rel(self, path):
        return path.relative_to(self.root).as_posix()

    def spaces(self):
        """{пространство имён: [типы по имени]} без пустых: тип без описания и без членов — служебный."""
        result = {}
        for api_type in sorted(self.types.values(), key=lambda api_type: api_type.full.lower()):
            if api_type.summary or api_type.members:
                result.setdefault(api_type.space or "(global)", []).append(api_type)
        return result


def grouped(api_type):
    """Члены по видам в порядке как у Unity: значения, поля, свойства, конструкторы, методы, события."""
    groups = {}
    for member in api_type.members:
        groups.setdefault(member.kind, []).append(member)
    return [(KINDS[kind], sorted(groups[kind], key=lambda member: member.name.lower())) for kind in ORDER if kind in groups]
