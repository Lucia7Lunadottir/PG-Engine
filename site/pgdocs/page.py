"""Шаблон страницы сайта, как docs.unity: шапка с разделами и поиском, слева меню раздела, в середине текст,
справа «На этой странице». Стиль — тёмная тема abyss с сайта Psyche Games (assets/docs.css)."""
import html

TABS = (("start", "С нуля", "start/begin.html"), ("manual", "Руководство", "index.html"), ("api", "Scripting API", "api/index.html"),
        ("editor", "Editor API", "editor/index.html"), ("dev", "Разработка движка", "dev.html"))


def inline(text):
    """Текст комментария: `код` — моноширинным."""
    parts = html.escape(text).split("`")
    return "".join(f"<code>{part}</code>" if index % 2 else part for index, part in enumerate(parts))


class PageWriter:
    def __init__(self, out):
        self.out = out

    def write(self, path, title, body, tab, menu="", toc=(), crumbs=()):
        """path — относительно out («api/PG-ObjectLink.html»). menu — HTML меню слева, toc — [(уровень, якорь, текст)]."""
        up = "../" * path.count("/")
        tabs = "".join(f'<a href="{up}{href}"{" aria-current=page" if key == tab else ""}>{label}</a>' for key, label, href in TABS)
        trail = " / ".join(f'<a href="{up}{href}">{html.escape(text)}</a>' if href else html.escape(text) for text, href in crumbs)
        side = "".join(f'<a class="toc{level}" href="#{anchor}">{html.escape(text)}</a>' for level, anchor, text in toc)
        page = f"""<!DOCTYPE html>
<html lang="ru">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<title>{html.escape(title)} — PG Engine</title>
<link rel="icon" type="image/png" href="{up}assets/PG.png">
<link rel="stylesheet" href="{up}assets/docs.css">
<script defer src="{up}assets/docs.js" data-root="{up}"></script>
</head>
<body>
<header class="SiteHeader">
  <a href="{up}index.html" class="SiteBrand"><img src="{up}assets/PG.png" alt="" class="MainIcon"><span>PG Engine</span><small>Документация</small></a>
  <nav class="Tabs" aria-label="Разделы">{tabs}</nav>
  <div class="Search"><input type="search" placeholder="Поиск: ObjectLink, Delay, тени…" aria-label="Поиск"><div class="Results" hidden></div></div>
  <button class="MenuButton" aria-label="Меню">☰</button>
</header>
<div class="Docs">
  <nav class="Menu" aria-label="Страницы раздела"><input class="Filter" type="search" placeholder="Фильтр" aria-label="Фильтр меню">{menu}</nav>
  <main class="Panel Content">
    <div class="Crumbs">{trail}</div>
    <h1>{html.escape(title)}</h1>
    {body}
  </main>
  <aside class="Toc">{"<b>На этой странице</b>" + side if side else ""}</aside>
</div>
</body>
</html>
"""
        target = self.out / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(page, encoding="utf-8")


def menu_html(groups, current, up=""):
    """groups — [(название группы, [(адрес, текст)])]; открыта группа с текущей страницей."""
    parts = []
    for name, links in groups:
        here = any(href == current for href, _ in links)
        items = "".join(f'<a href="{up}{href}"{" aria-current=page" if href == current else ""}>{html.escape(text)}</a>' for href, text in links)
        parts.append(f'<details{" open" if here else ""}><summary>{html.escape(name)}</summary>{items}</details>')
    return "".join(parts)
