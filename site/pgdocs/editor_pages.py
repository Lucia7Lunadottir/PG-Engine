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
        self.home_of = {class_name.name: module for module in code.modules for class_name in module.classes}      # класс → его файл
        self.groups = [(layer, [(f"editor/{module.slug}.html", module.key) for module in modules])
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
            for module in modules:
                first = module.summary.split("\n")[0]
                rows.append(f'<tr><td><a href="{module.slug}.html">{module.key}</a></td><td>{inline(first)}</td></tr>')
            rows.append("</tbody></table></div>")
        self.writer.write("editor/index.html", "Editor API", lead + "".join(rows), "editor", menu_html(self.groups, "", "../"), toc)

    # --- страница файла ---------------------------------------------------------------------------
    def _module(self, module):
        url = f"editor/{module.slug}.html"
        parts = [f'<p class="Meta">файл <code>editor/pg_editor/{module.key}.py</code> · слой <code>{module.layer}</code></p>',
                 paragraphs(module.summary, "Описания файла пока нет.")]
        toc = []
        for class_name in module.classes:
            toc.append((2, class_name.name, class_name.name))
            parts.append(self._class(module, class_name))
        if module.functions:
            toc.append((2, "functions", "Функции файла"))
            parts.append('<h2 id="functions">Функции файла</h2><div class="Members">')
            parts += [self._function(module, function) for function in module.functions]
            parts.append("</div>")
        self.search.append({"t": module.key, "u": url, "k": "Editor API", "x": module.summary[:300]})
        crumbs = (("Editor API", "editor/index.html"), (module.layer, f"editor/index.html#{module.layer}"))
        self.writer.write(url, module.key.split("/")[-1], "".join(parts), "editor", menu_html(self.groups, url, "../"), toc, crumbs)

    def _class(self, module, class_info):
        parts = [f'<h2 id="{class_info.name}">{class_info.name}</h2>']
        if class_info.bases:
            parts.append(f'<p class="Meta">сделан из {", ".join(self._base(base) for base in class_info.bases)} · строка {class_info.line}</p>')
        parts.append(paragraphs(class_info.summary))
        if class_info.signals:
            parts.append(self._signals(class_info))
        parts.append('<div class="Members">')
        parts += [self._function(module, method) for method in class_info.methods]
        parts.append("</div>")
        self.search.append({"t": class_info.name, "u": f"editor/{module.slug}.html#{class_info.name}", "k": f"Editor API · {module.key}", "x": class_info.summary[:300]})
        return "".join(parts)

    def _base(self, name):
        """Класс Qt — ссылка на doc.qt.io, наш — на его страницу, остальное — просто имя."""
        if name.startswith("Q") and name[1:2].isupper():
            return f'<a href="{QT_DOCS.format(name.lower())}"><code>{name}</code></a>'
        if name in self.home_of:
            return f'<a href="{self.home_of[name].slug}.html#{name}"><code>{name}</code></a>'
        return f"<code>{html.escape(name)}</code>"

    def _signals(self, class_info):
        rows = "".join(f"<tr><td><code>{signal.name}({html.escape(signal.types)})</code></td><td>{inline(signal.note)}</td></tr>" for signal in class_info.signals)
        return f'<h3>Сигналы (события)</h3><div class="table"><table><tbody>{rows}</tbody></table></div>'

    def _function(self, module, function):
        sign = highlight(function.signature, PythonLexer(), SIGN).strip()
        kind = ' <span class="Kind">внутренняя</span>' if function.private else ""
        self.search.append({"t": function.anchor, "u": f"editor/{module.slug}.html#{function.anchor}", "k": f"Editor API · {module.key}", "x": function.summary[:200]})
        return (f'<div class="Member" id="{html.escape(function.anchor)}"><pre class="code sign"><code>{sign}</code></pre>'
                f'<p class="Meta">строка {function.line}{kind}</p>{paragraphs(function.summary)}{self._users(module, function)}</div>')

    def _users(self, event, function):
        """Где вызывают: ссылки на файлы, которые импортируют этот модуль (или класс) и зовут функцию."""
        if function.name.startswith("__") or function.name.endswith("Event"):
            return ""                                               # конструктор и события Qt зовёт сам Qt
        if function.private:
            return '<p class="Meta">Вызывают: только внутри этого файла (имя с «_» — для своих).</p>'
        owners = {event.key.split("/")[-1], function.owner or function.name}
        users = self.code.usage.users(function.name, event.key, owners)
        if not users:
            return (f'<p class="Meta">Снаружи по импорту не найдено: вызывают в этом файле, или объект передают готовым '
                    f'(как <code>doc</code>) — тогда ищи <code>.{function.name}(</code> по папке редактора.</p>')
        links = ", ".join(f'<a href="{user.replace("/", "-")}.html"><code>{user}</code></a>' for user in users)
        return f'<p class="Meta">Вызывают: {links}</p>'
