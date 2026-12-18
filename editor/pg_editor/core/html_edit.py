"""Правка текста HTML. Где какой элемент, говорит движок: source = [начало, конец открывающего тега, начало закрывающего, конец].

Меняется только нужный кусочек: отступы, комментарии и всё остальное в файле остаются как были.
"""
import html as entities
import re

ALONE = ("img", "br", "hr", "input", "progress")        # внутрь не положить
_ATTRIBUTE = re.compile(r"""\s+([\w:-]+)(?:\s*=\s*("[^"]*"|'[^']*'|[^\s"'>]+))?""")


def is_words(source):
    """Просто текст, без своего тега."""
    return source[0] == source[1] < source[3]


def attribute(text, source, name, value):
    """Задать атрибут тега; None — убрать. Простой текст сначала получает тег."""
    if is_words(source):
        if value is None:
            return text
        start = source[0]
        end = source[3]
        return attribute(f"{text[:start]}<span>{text[start:end]}</span>{text[end:]}", [start, start + 6, 0, 0], name, value)
    start = source[0]
    end = source[1]
    tag = text[start:end]
    new = "" if value is None else f' {name}="{entities.escape(value, quote=True)}"'
    head = re.match(r"<[\w:-]+", tag).end()
    for found in _ATTRIBUTE.finditer(tag, head):
        if found.group(1).lower() == name:
            return text[:start] + tag[:found.start()] + new + tag[found.end():] + text[end:]
    return text[:start + head] + new + text[start + head:]


def style(text, element, values):
    """Поменять свойства в style="…"; пустое значение убирает свойство."""
    own = dict(element["own"])
    for name, value in values.items():
        own.pop(name, None)
        if value:
            own[name] = value
    return attribute(text, element["source"], "style", "; ".join(f"{key}: {value}" for key, value in own.items()) or None)


def words(text, element, value):
    """Надпись элемента без детей."""
    _start, inside, close, _end = element["source"]
    return text[:inside] + entities.escape(value, quote=False).replace("\n", "<br>") + text[close:]


def remove(text, element):
    """Вместе со строкой, если она опустела."""
    start, _open, _close, end = element["source"]
    left = start
    while left > 0 and text[left - 1] in " \t":
        left -= 1
    if left > 0 and text[left - 1] == "\n" and (end >= len(text) or text[end] == "\n"):
        start = left - 1
    return text[:start] + text[end:]


def place(element, where):
    """Место в тексте: above — перед элементом, below — после, into — внутри в конце."""
    start, _open, close, end = element["source"]
    if where == "into" and element["tag"] in ALONE:
        where = "below"
    return {"above": start, "below": end, "into": close}[where]


def insert(text, element, where, snippet):
    """(новый текст, где теперь начинается вставленное)."""
    at = place(element, where)
    indent = re.search(r"[ \t]*$", text[:element["source"][0]]).group() + ("  " if where == "into" else "")
    before = "" if at == 0 or text[:at].endswith("\n") else "\n" + indent
    after = "\n" + indent[:-2] if where == "into" and not text[at:].startswith("\n") else ""
    return text[:at] + before + snippet + after + text[at:], at + len(before)


def move(text, element, target, where):
    """Переставить. (новый текст, новое начало) или None — внутрь самого себя нельзя."""
    start, _open, _close, end = element["source"]
    at = place(target, where)
    if start < at < end or target["source"][0] == start:
        return None
    piece = text[start:end]
    if at <= start:
        return text[:at] + piece + text[at:start] + text[end:], at
    return text[:start] + text[end:at] + piece + text[at:], at - len(piece)
