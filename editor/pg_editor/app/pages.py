"""Связывает дизайнер страниц с файлами .html и движком, который их раскладывает."""
import logging
from pathlib import Path

from PyQt6.QtCore import QObject
from PyQt6.QtGui import QGuiApplication, QImage

from ..core import rects, ui_presets
from ..engine.pages import PageLink
from ..kit import tr
from ..core.free_name import free_path

log = logging.getLogger("pg")
STARTER = """<!doctype html>
<html><head><meta charset="utf-8">
<style>
  body { color: #ffffff; font-size: 20px }
  .menu { position: absolute; left: 80px; top: 120px; width: 340px; display: flex; flex-direction: column; gap: 14px }
  button { transition: all .15s }
</style>
</head><body>
<div class="menu">
  <h1>%s</h1>
  <button autofocus>%s</button>
  <button>%s</button>
</div>
</body></html>
"""


class PageActions(QObject):
    def __init__(self, doc, workspace, designer, show):
        """show() — переключиться на вкладку."""
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        self.designer = designer
        self.show = show
        self.link = PageLink()
        self.canvas_link = PageLink()
        self.canvas_link.laid.connect(designer.model.laid)
        self.loaded = {}                # что было в файле, когда его прочитали
        QGuiApplication.instance().applicationStateChanged.connect(self.look_at_disk)
        self.model = designer.pages.model
        self.model.wanted.connect(self._lay)
        self.link.laid.connect(self._laid)
        designer.model.wanted.connect(self._lay_canvas)
        designer.page_wanted.connect(self.open_key)
        designer.new_page.connect(self.new)
        workspace.project_opened.connect(lambda _folder: self.open_key(""))
        workspace.saving.connect(self._save)
        doc.loaded.connect(self._reopen)

    @property
    def project(self):
        return Path(self.workspace.project).resolve()

    def files(self):
        if not self.workspace.project:
            return []
        return sorted(path.relative_to(self.project).as_posix() for path in self.project.rglob("*.html") if not any(part.startswith(".") for part in path.relative_to(self.project).parts))

    def _lay(self, html):
        width, height = self.model.look.screen
        self.link.ask(html=html, file=self.model.file, project=str(self.project), width=width, height=height)

    def _lay_canvas(self, message):
        self.canvas_link.ask(project=str(self.project) if self.workspace.project else "", **message)

    def _laid(self, answer):
        self.model.laid(answer)

    def drop_picture(self, path, x, y):
        """Бросили картинку на холст: новый Image её размера."""
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        if path is None:                    # скопировать в проект не вышло, об этом уже сказано
            return
        path, picture = Path(path).resolve(), QImage(str(path))
        if not path.is_relative_to(self.project) or picture.isNull():
            return
        width = float(picture.width())
        height = float(picture.height())
        item = ui_presets.create(self.doc, "ui_image", values={"Image": {"Sprite": path.relative_to(self.project).as_posix()}, "RectTransform": {"Size": [width, height]}})
        model = self.designer.model
        rect = rects.placed(self.doc.data["scene"][item]["components"]["RectTransform"], (x - width / 2, y - height / 2, width, height), model.parent_box(item))
        self.doc.patch("edit.create", "scene", item, ["components", "RectTransform"], rect)

    def open(self, path):
        self.open_key(Path(path).resolve().relative_to(self.project).as_posix())
        self.show()

    def open_key(self, key):
        """«» — холст сцены."""
        if key and key not in self.doc.data["pages"]:
            try:
                self._read(key)
            except (OSError, ValueError) as error:
                self.workspace.error("file.open_failed", error)
                key = ""
        if key:
            self.doc.select("scene", [])        # Delete на странице не должен убрать невидимое со сцены
        self.designer.show_pages(self.files(), key)
        self.model.open(key)

    def _read(self, key):
        html = (self.project / key).read_text(encoding="utf-8")
        self.doc.data["pages"][key], self.loaded[key] = {"html": html}, html

    def look_at_disk(self, _state=None):
        """Вернулись в редактор: файл могли поправить в другой программе. Что не трогали здесь, берём оттуда."""
        if not self.workspace.project:
            return
        for key, page in self.doc.data["pages"].items():
            path = self.project / key
            try:
                if page["html"] == self.loaded.get(key) and path.exists() and path.read_text(encoding="utf-8") != page["html"]:
                    self._read(key)
            except (OSError, ValueError):
                continue
        if self.model.file:
            self.model.refresh()

    def _reopen(self):
        """Открыли другую сцену: страница на вкладке остаётся."""
        key = self.model.file
        self.open_key(key if key and self.workspace.project and (self.project / key).exists() else "")

    def _save(self):
        if not self.workspace.project:
            return
        for key, page in self.doc.data["pages"].items():
            if page["html"] == self.loaded.get(key):
                continue                        # здесь не меняли
            path = self.project / key
            if path.exists() and path.read_text(encoding="utf-8") not in (self.loaded.get(key), page["html"]):
                path = free_path(path.parent, f"{path.stem} ({tr('page.conflict')})", path.suffix)
                log.warning("%s %s", tr("page.conflict_told"), path.name)     # чужую правку не затираем
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(page["html"], encoding="utf-8")
            self.loaded[key] = page["html"]

    def new(self):
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        folder = self.project / "Pages"
        try:
            folder.mkdir(exist_ok=True)
            path = free_path(folder, str(tr("page.name")), ".html")
            path.write_text(STARTER % (tr("page.name"), tr("page.start"), tr("page.leave")), encoding="utf-8")
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.open(path)

    def stop(self):
        self.link.stop()
        self.canvas_link.stop()
