"""Собрать сайт документации: python3 site/build.py → site/out/index.html (открыть в браузере или выложить папку).

Три раздела, как у docs.unity: «Руководство» и «Разработка движка» — из docs/*.md (что куда — site/nav.json),
«Scripting API» — из комментариев /// в engine/src, «Editor API» — из кода редактора (pgdocs/editor_code.py). Внутренние записки (STATUS, PLAN, WORKING…) на сайт не идут:
их нет в nav.json. Новая страница = файл в docs + строка в nav.json."""
import html
import json
import shutil
import sys
from pathlib import Path

from pygments import highlight
from pygments.formatters import HtmlFormatter
from pygments.lexers import CSharpLexer

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from pgdocs.api import ApiReader, grouped  # noqa: E402
from pgdocs.editor_code import EditorCode  # noqa: E402
from pgdocs.editor_pages import EditorPages  # noqa: E402
from pgdocs.manual import Manual  # noqa: E402
from pgdocs.page import PageWriter, inline, menu_html  # noqa: E402

ROOT = HERE.parent
SIGN = HtmlFormatter(nowrap=True)
SECTIONS = ("start", "manual", "dev")           # разделы из docs (nav.json); API — отдельно
HOMES = {"start": ("С нуля", "start/begin.html"), "manual": ("Руководство", "index.html"), "dev": ("Разработка движка", "dev.html")}


class Site:
    def __init__(self, out):
        self.out = Path(out)
        self.nav = json.loads((HERE / "nav.json").read_text(encoding="utf-8"))
        keys = [item for section in SECTIONS for _g, items in self.nav[section] for item in items]
        self.manual = Manual(ROOT / "docs", keys)
        self.api = ApiReader(ROOT / "engine/src", self.nav["api"])
        self.writer, self.search = PageWriter(self.out), []

    def build(self):
        if self.out.exists():
            shutil.rmtree(self.out)
        (self.out / "assets").mkdir(parents=True)
        for asset in (HERE / "assets").iterdir():
            shutil.copy(asset, self.out / "assets" / asset.name)
        for section in SECTIONS:
            self._docs(section)
        self._home()
        self._dev_home()
        self._api()
        EditorPages(self.writer, self.search, EditorCode(ROOT / "editor/pg_editor")).write()
        # скрипт, а не .json: открытый с диска сайт (file://) браузер не пускает читать файлы через fetch
        (self.out / "assets/search.js").write_text("window.PG_SEARCH = " + json.dumps(self.search, ensure_ascii=False) + ";\n", encoding="utf-8")
        missing = [item for section in SECTIONS for _g, items in self.nav[section] for item in items if item not in self.manual.pages]
        return missing

    # --- руководство и разработка ---------------------------------------------------------------
    def _groups(self, section):
        return [(name, [(self.manual.pages[item].url, self.manual.pages[item].title) for item in items if item in self.manual.pages])
                for name, items in self.nav[section]]

    def _docs(self, section):
        groups = self._groups(section)
        for name, items in self.nav[section]:
            for key in items:
                page = self.manual.pages.get(key)
                if page is None:
                    continue
                up = "../" * page.url.count("/")
                home = HOMES[section]
                crumbs = (home,) if name == home[0] else (home, (name, None))      # «С нуля / С нуля» — лишнее
                self.writer.write(page.url, page.title, page.body, section, menu_html(groups, page.url, up), page.headings, crumbs)
                self.search.append({"t": page.title, "u": page.url, "k": name, "x": page.text[:4000]})
                for _level, anchor, text in page.headings:
                    self.search.append({"t": text, "u": f"{page.url}#{anchor}", "k": page.title, "x": ""})

    def _cards(self, section):
        cards = []
        for name, links in self._groups(section):
            items = "".join(f'<a href="{href}">{html.escape(text)}</a>' for href, text in links)
            cards.append(f'<section class="Card"><h2>{html.escape(name)}</h2>{items}</section>')
        return f'<div class="Cards">{"".join(cards)}</div>'

    def _home(self):
        intro = ("<p class=\"Lead\">Впервые здесь и страшно? Начни с раздела <a href=\"start/begin.html\"><b>С нуля</b></a> — "
                 "там все слова простым языком и первая правка за руку.</p>"
                 "<p class=\"Lead\">PG Engine — движок для пони-игр: толпы, Steam Deck, C#. Здесь — как делать игры "
                 "в редакторе и коде (<b>Руководство</b>), что умеет каждый класс (<b>Scripting API</b>) и как устроен "
                 "и меняется сам движок (<b>Разработка движка</b>).</p>")
        self.writer.write("index.html", "Руководство", intro + self._cards("manual"), "manual", menu_html(self._groups("manual"), ""))

    def _dev_home(self):
        intro = ("<p class=\"Lead\">Для тех, кто меняет сам движок и редактор: из чего они состоят, как идут данные, "
                 "как добавить своё и на чём мы уже спотыкались.</p>")
        self.writer.write("dev.html", "Разработка движка", intro + self._cards("dev"), "dev", menu_html(self._groups("dev"), ""))

    # --- Scripting API ---------------------------------------------------------------------------
    def _api(self):
        spaces = self.api.spaces()
        groups = [(space, [(f"api/{type.slug}.html", type.name) for type in types]) for space, types in spaces.items()]
        rows = []
        for space, types in spaces.items():
            rows.append(f'<h2 id="{space}">{space}</h2><div class="table"><table><tbody>')
            rows += [f'<tr><td><a href="{type.slug}.html">{type.name}</a> <span class="Kind">{type.kind}</span></td><td>{inline(type.summary)}</td></tr>'
                     for type in types]
            rows.append("</tbody></table></div>")
        toc = [(2, space, space) for space in spaces]
        lead = ("<p class=\"Lead\">Все открытые классы, структуры и перечисления для кода игры. Описания — из комментариев "
                "<code>///</code> в исходниках движка: поправила комментарий — после сборки сайта поправилось здесь.</p>")
        self.writer.write("api/index.html", "Scripting API", lead + "".join(rows), "api", menu_html(groups, "", "../"), toc)
        for space, types in spaces.items():
            for api_type in types:
                self._api_type(api_type, groups, space)

    def _api_type(self, api_type, groups, space):
        url = f"api/{api_type.slug}.html"
        parts = [f'<p class="Meta"><span class="Kind">{api_type.kind}</span> в <code>{space}</code> · <code>{api_type.source}</code></p>',
                 f'<p class="Lead">{inline(api_type.summary) or "Описания пока нет."}</p>']
        toc = []
        for title, members in grouped(api_type):
            anchor = title.lower().replace(" ", "-")
            toc.append((2, anchor, title))
            parts.append(f'<h2 id="{anchor}">{title}</h2><div class="Members">')
            for member in members:
                sign = highlight(member.signature, CSharpLexer(), SIGN).strip()
                parts.append(f'<div class="Member" id="{html.escape(member.name)}"><pre class="code sign"><code>{sign}</code></pre>'
                             f'<p>{inline(member.summary) or "<span class=Muted>Без описания.</span>"}</p></div>')
                self.search.append({"t": f"{api_type.name}.{member.name}", "u": f"{url}#{member.name}", "k": "API", "x": member.summary})
            parts.append("</div>")
        self.search.append({"t": api_type.name, "u": url, "k": f"API · {space}", "x": api_type.summary})
        self.writer.write(url, api_type.name, "".join(parts), "api", menu_html(groups, url, "../"), toc,
                          (("Scripting API", "api/index.html"), (space, f"api/index.html#{space}")))


if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / "out"
    missing = Site(out).build()
    print(f"Готово: {out / 'index.html'}" + (f"\nНет файлов в docs: {', '.join(missing)}" if missing else ""))
