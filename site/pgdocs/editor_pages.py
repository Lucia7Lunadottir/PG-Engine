"""
Страницы «Editor API»: по странице на файл редактора, на ней каждый класс и каждая функция отдельно —
описание, сигналы, от какого класса Qt он сделан (со ссылкой на документацию Qt) и где его вызывают.

Данные читает editor_code.py; здесь только HTML.
"""
import html

from pygments import highlight
from pygments.formatters import HtmlFormatter
from pygments.lexers import PythonLexer

from .editor_code import LAYERS
from .page import inline, menu_html

SIGN = HtmlFormatter(nowrap=True)
QT_DOCS = "https://doc.qt.io/qt-6/{}.html"


def paragraphs(text, empty="Без описания."):
    """Описание из тройных кавычек: абзацы через пустую строку."""
    if not text.strip():
        return f'<p><span class="Muted">{empty}</span></p>'
    return "".join(f"<p>{inline(block.strip())}</p>" for block in text.split("\n\n") if block.strip())


class EditorPages:
    def __init__(self, writer, search, code):
        self.writer = writer
        self.search = search
        self.code = code
        self.home_of = {c.name: m for m in code.modules for c in m.classes}      # класс → его файл
        self.groups = [(layer, [(f"editor/{m.slug}.html", m.key) for m in modules])
                       for layer, modules in code.layers().items()]

    def write(self):
        self._index()
        for module in self.code.modules:
            self._module(module)

    # --- главная раздела --------------------------------------------------------------------------
    def _index(self):
        lead = ("<p class=\"Lead\">Код редактора (Python, PyQt6) — по странице на файл. На странице — каждый класс и "
                "каждая функция отдельно: что делает, от какого класса Qt сделан, какие у него сигналы и <b>где его "
                "вызывают</b>. Описания — из тройных кавычек в начале файла, класса и функции: дописала их — после "
                "<code>python3 site/build.py</code> они здесь. Как читать PyQt — «PyQt для того, кто знает C# и UI "
                "Toolkit» в «Разработке движка».</p>")
        rows = []
        toc = []
        for layer, modules in self.code.layers().items():
            toc.append((2, layer, layer))
            rows.append(f'<h2 id="{layer}">{layer}/</h2><p>{html.escape(LAYERS.get(layer, ""))}</p>')
            rows.append('<div class="table"><table><tbody>')
            for m in modules:
                first = m.summary.split("\n")[0]
                rows.append(f'<tr><td><a href="{m.slug}.html">{m.key}</a></td><td>{inline(first)}</td></tr>')
            rows.append("</tbody></table></div>")
        self.writer.write("editor/index.html", "Editor API", lead + "".join(rows), "editor", menu_html(self.groups, "", "../"), toc)

    # --- страница файла ---------------------------------------------------------------------------
    def _module(self, m):
        url = f"editor/{m.slug}.html"
        parts = [f'<p class="Meta">файл <code>editor/pg_editor/{m.key}.py</code> · слой <code>{m.layer}</code></p>',
                 paragraphs(m.summary, "Описания файла пока нет.")]
        toc = []
        for c in m.classes:
            toc.append((2, c.name, c.name))
            parts.append(self._class(m, c))
        if m.functions:
            toc.append((2, "functions", "Функции файла"))
            parts.append('<h2 id="functions">Функции файла</h2><div class="Members">')
            parts += [self._function(m, f) for f in m.functions]
            parts.append("</div>")
        self.search.append({"t": m.key, "u": url, "k": "Editor API", "x": m.summary[:300]})
        crumbs = (("Editor API", "editor/index.html"), (m.layer, f"editor/index.html#{m.layer}"))
        self.writer.write(url, m.key.split("/")[-1], "".join(parts), "editor", menu_html(self.groups, url, "../"), toc, crumbs)

    def _class(self, m, c):
        parts = [f'<h2 id="{c.name}">{c.name}</h2>']
        if c.bases:
            parts.append(f'<p class="Meta">сделан из {", ".join(self._base(b) for b in c.bases)} · строка {c.line}</p>')
        parts.append(paragraphs(c.summary))
        if c.signals:
            parts.append(self._signals(c))
        parts.append('<div class="Members">')
        parts += [self._function(m, f) for f in c.methods]
        parts.append("</div>")
        self.search.append({"t": c.name, "u": f"editor/{m.slug}.html#{c.name}", "k": f"Editor API · {m.key}", "x": c.summary[:300]})
        return "".join(parts)

    def _base(self, name):
        """Класс Qt — ссылка на doc.qt.io, наш — на его страницу, остальное — просто имя."""
        if name.startswith("Q") and name[1:2].isupper():
            return f'<a href="{QT_DOCS.format(name.lower())}"><code>{name}</code></a>'
        if name in self.home_of:
            return f'<a href="{self.home_of[name].slug}.html#{name}"><code>{name}</code></a>'
        return f"<code>{html.escape(name)}</code>"

    def _signals(self, c):
        rows = "".join(f"<tr><td><code>{s.name}({html.escape(s.types)})</code></td><td>{inline(s.note)}</td></tr>" for s in c.signals)
        return f'<h3>Сигналы (события)</h3><div class="table"><table><tbody>{rows}</tbody></table></div>'

    def _function(self, m, f):
        sign = highlight(f.signature, PythonLexer(), SIGN).strip()
        kind = ' <span class="Kind">внутренняя</span>' if f.private else ""
        self.search.append({"t": f.anchor, "u": f"editor/{m.slug}.html#{f.anchor}", "k": f"Editor API · {m.key}", "x": f.summary[:200]})
        return (f'<div class="Member" id="{html.escape(f.anchor)}"><pre class="code sign"><code>{sign}</code></pre>'
                f'<p class="Meta">строка {f.line}{kind}</p>{paragraphs(f.summary)}{self._users(m, f)}</div>')

    def _users(self, m, f):
        """Где вызывают: ссылки на файлы, которые импортируют этот модуль (или класс) и зовут функцию."""
        if f.name.startswith("__") or f.name.endswith("Event"):
            return ""                                               # конструктор и события Qt зовёт сам Qt
        if f.private:
            return '<p class="Meta">Вызывают: только внутри этого файла (имя с «_» — для своих).</p>'
        owners = {m.key.split("/")[-1], f.owner or f.name}
        users = self.code.usage.users(f.name, m.key, owners)
        if not users:
            return (f'<p class="Meta">Снаружи по импорту не найдено: вызывают в этом файле, или объект передают готовым '
                    f'(как <code>doc</code>) — тогда ищи <code>.{f.name}(</code> по папке редактора.</p>')
        links = ", ".join(f'<a href="{u.replace("/", "-")}.html"><code>{u}</code></a>' for u in users)
        return f'<p class="Meta">Вызывают: {links}</p>'
