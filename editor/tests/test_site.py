"""Сайт документации (site/build.py) собирается, все страницы из site/nav.json на месте, ссылки не битые."""
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def test_site_builds_without_broken_links(tmp_path):
    done = subprocess.run([sys.executable, str(ROOT / "site/build.py"), str(tmp_path)], capture_output=True, text=True, timeout=300)
    assert done.returncode == 0, done.stderr
    assert "Нет файлов" not in done.stdout, done.stdout                  # страница из nav.json пропала из docs
    pages = list(tmp_path.rglob("*.html"))
    broken = [(p.name, href) for p in pages for href in re.findall(r'href="(?![a-z]+:)([^"#]+)', p.read_text(encoding="utf-8"))
              if not (p.parent / href).resolve().exists()]
    assert not broken, broken[:10]
    link = (tmp_path / "api/PG-ObjectLink.html").read_text(encoding="utf-8")
    assert "CallLater" in link and "Implements" in link                   # API из комментариев /// движка
    assert "PG_SEARCH" in (tmp_path / "assets/search.js").read_text(encoding="utf-8")
    assert not (tmp_path / "status.html").exists()                        # внутренние записки на сайт не идут
    page = (tmp_path / "editor/panels-inspector-model_contents.html").read_text(encoding="utf-8")       # Editor API из кода редактора
    assert 'id="ModelMaterials._slot"' in page and "doc.qt.io/qt-6/qwidget.html" in page
    assert 'href="panels-inspector-page_parts.html"' in page               # «где вызывают»: model_page — в panels/inspector/page_parts.py
