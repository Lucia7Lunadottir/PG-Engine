"""Связывает окно «Настройки» (оно на C#: engine/src/PG.Editor/Settings) с редактором: какая страница открыта и что на ней.
Страницы — core/settings_pages.py. Настройки проекта лежат в файле Settings.pgsettings (core/project_settings.py) и
записываются сразу; компоненты сцены (Post Processing, Sky…) правятся в документе, как в «Свойствах», и отменяются Ctrl+Z.
Команды для окна — app/remote_settings.py; запись в файл и в движок — app/settings.py."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import presets, project_settings, schema
from ..core import settings_pages
from ..kit import tr


class SettingsLink(QObject):
    changed = pyqtSignal()                  # окну — перечитать
    saved = pyqtSignal(dict)                # настройки проекта поменялись: записать в файл и сказать движку
    link = pyqtSignal(str)                  # открыть другое окно (страница-ссылка)

    def __init__(self, doc, workspace):
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        self.loaded = None                  # для какого проекта прочитаны values
        self.values = project_settings.load(None)
        self.page = next(iter(settings_pages.GROUPS.values()))[0].name
        workspace.project_opened.connect(lambda _folder: self.changed.emit())

    def _values(self):
        """Настройки открытого проекта: читаются из файла один раз на проект."""
        if self.loaded != self.workspace.project:
            self.loaded = self.workspace.project
            self.values = project_settings.load(self.loaded)
        return self.values

    def target(self, name):
        """Объект сцены, на котором висит компонент страницы; None — такого в сцене нет."""
        return next((entity_id for entity_id, entity in self.doc.data["scene"].items() if name in entity["components"]), None)

    # --- что показано ----------------------------------------------------------------------------------
    def choose(self, name):
        """Показать страницу по имени."""
        if settings_pages.find(name) is not None and name != self.page:
            self.page = name
            self.changed.emit()

    def state(self):
        """Список страниц (со словами для поиска) и открытая страница целиком."""
        groups = [{"title": str(tr(key)), "pages": [{"name": page.name, "title": str(tr(page.title)), "words": settings_pages.words(page, tr)}
                                                     for page in group]} for key, group in settings_pages.GROUPS.items()]
        return {"groups": groups, "page": self.page, "shown": self._shown(settings_pages.find(self.page))}

    def _shown(self, page):
        """Открытая страница: её вид, поля (как их описывает схема) и значения проекта; у страницы сцены — id объекта."""
        target = self.target(page.name) if page.kind == settings_pages.SCENE else None
        fields = schema.plain({page.name: page.fields})[page.name] if page.kind in (settings_pages.PROJECT, settings_pages.SCENE) else []
        return {"name": page.name, "kind": page.kind, "title": str(tr(page.title)), "hint": str(tr(f"{page.title}_hint")), "fields": fields,
                "values": self._values().get(page.name, {}) if page.kind == settings_pages.PROJECT else {}, "target": target or ""}

    # --- правки ----------------------------------------------------------------------------------------
    def set(self, name, value):
        """Поменять настройку проекта на открытой странице. False — такой нет."""
        page = settings_pages.find(self.page)
        if page.kind != settings_pages.PROJECT or name not in {field.name for field in page.fields}:
            return False
        values = self._values()
        self.values = {**values, page.name: {**values[page.name], name: value}}
        self.saved.emit(self.values)
        self.changed.emit()
        return True

    def add(self):
        """Страница сцены, а её компонента в сцене ещё нет: создать объект с ним. False — создавать нечего."""
        page = settings_pages.find(self.page)
        if page.kind != settings_pages.SCENE or not page.preset or self.target(page.name) is not None:
            return False
        presets.create(self.doc, page.preset)
        return True

    def go(self, name):
        """Страница-ссылка: открыть другое окно."""
        self.link.emit(name)
