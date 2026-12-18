"""«Руководство» и «Разработка движка»: страницы из docs/*.md.

Markdown → HTML через markdown-it (таблицы включены), код подсвечивает pygments. Заголовкам ## и ### даём якоря —
из них справа «На этой странице». Ссылки на другие .md и упоминания `docs/X.md` в тексте становятся ссылками
на страницы сайта, если такая страница есть; ссылки на файлы движка — на GitHub не ведём, оставляем текстом."""
import html
import posixpath
import re
from dataclasses import dataclass, field
from pathlib import Path

from markdown_it import MarkdownIt
from pygments import highlight
from pygments.formatters import HtmlFormatter
from pygments.lexers import get_lexer_by_name
from pygments.util import ClassNotFound

FORMATTER = HtmlFormatter(nowrap=True)
LEXERS = {"csharp": "csharp", "cs": "csharp", "python": "python", "py": "python", "html": "html", "css": "css", "json": "json",
          "sh": "bash", "bash": "bash", "hlsl": "glsl", "glsl": "glsl", "xml": "xml", "uxml": "xml", "": None}


@dataclass
class DocPage:
    key: str                  # «LOGIC», «dev/GENERATOR»
    title: str
    body: str                 # HTML
    headings: list = field(default_factory=list)       # [(уровень, якорь, текст)]
    text: str = ""            # для поиска

    @property
    def url(self):
        return f"{self.key.lower()}.html"


def slug(text, taken):
    base = re.sub(r"[^\w\- ]", "", text.lower()).strip().replace(" ", "-") or "part"
    name, number = base, 2
    while name in taken:
        name, number = f"{base}-{number}", number + 1
    taken.add(name)
    return name


def _code(content, language, _attrs):
    name = LEXERS.get(language.strip().lower(), language.strip().lower())
    try:
        lexer = get_lexer_by_name(name) if name else None
    except ClassNotFound:
        lexer = None
    inner = highlight(content, lexer, FORMATTER) if lexer else html.escape(content)
    return f'<pre class="code"><code>{inner}</code></pre>'


class Manual:
    """Все страницы обоих разделов: pages — {ключ: DocPage}."""

    def __init__(self, docs, keys):
        self.docs, self.pages = Path(docs), {}
        self.md = MarkdownIt("commonmark", {"highlight": _code, "html": False}).enable("table").enable("strikethrough")
        self.known = set(keys)
        for key in keys:
            path = self.docs / f"{key}.md"
            if path.exists():
                self.pages[key] = self._page(key, path.read_text(encoding="utf-8"))

    def _page(self, key, source):
        title = next((line[2:].strip() for line in source.splitlines() if line.startswith("# ")), key)
        source = re.sub(r"^# .*\n", "", source, count=1, flags=re.M)
        body = self.md.render(source)
        page = DocPage(key, title, "")
        taken = set()

        def anchor(match):
            level, inner = match.group(1), match.group(2)
            plain = html.unescape(re.sub(r"<[^>]+>", "", inner))
            name = slug(plain, taken)
            page.headings.append((int(level), name, plain))
            return f'<h{level} id="{name}">{inner}<a class="anchor" href="#{name}">#</a></h{level}>'

        body = re.sub(r"<h([23])>(.*?)</h\1>", anchor, body)
        body = self._links(body, key)
        page.body = body.replace("<table>", '<div class="table"><table>').replace("</table>", "</table></div>")
        page.text = re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", body)))
        return page

    def _target(self, name, here):
        """Имя файла из docs → адрес страницы относительно here; None — такой страницы на сайте нет."""
        name = name.removeprefix("docs/").removesuffix(".md")
        folder = here.rsplit("/", 1)[0] + "/" if "/" in here else ""
        # сначала рядом с этой страницей (start/WORDS из start/BEGIN), потом от корня docs, потом в dev/
        key = next((key_name for key_name in (posixpath.normpath(folder + name), name, f"dev/{name}") if key_name in self.known), None)
        if key is None:
            return None
        depth = here.count("/")
        return "../" * depth + f"{key.lower()}.html"

    def _links(self, body, here):
        def real(match):
            href, rest = match.group(1), match.group(2)
            target = self._target(href.split("#")[0], here) if href.split("#")[0].endswith(".md") else None
            if target:
                anchor = "#" + href.split("#")[1] if "#" in href else ""
                return f'<a href="{target}{anchor}"{rest}>'
            return match.group(0)

        def mention(match):
            target = self._target(match.group(1), here)
            return f'<a href="{target}"><code>{match.group(1)}</code></a>' if target else match.group(0)

        body = re.sub(r'<a href="([^"]+)"([^>]*)>', real, body)
        return re.sub(r"<code>((?:docs/)?(?:dev/)?[A-Z_]+\.md)</code>", mention, body)
