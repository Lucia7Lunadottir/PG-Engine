"""Какие страницы есть в «Настройках». Новая страница — новая строка здесь и слова для поиска в locales.
Само окно — на C# (engine/src/PG.Editor/Settings); что ему показать — app/settings_link.py."""
from dataclasses import dataclass

from . import schema

# embed — окно целиком прямо на странице
PROJECT = "project"
SCENE = "scene"
LINK = "link"
EMBED = "embed"


@dataclass(frozen=True)
class Page:
    kind: str               # настройка проекта, компонент сцены или ссылка на другое окно
    name: str               # страница настроек (struct с [SettingsPage("project/…")] в engine/src/PG.Game/Settings), имя компонента или имя команды
    preset: str = ""        # чем создать, если в сцене ещё нет

    @property
    def title(self):
        return f"settings.{self.name}"

    @property
    def fields(self):
        return {PROJECT: schema.SETTINGS, SCENE: schema.COMPONENTS, LINK: {}, EMBED: {}}[self.kind].get(self.name, ())


# заголовок -> страницы под ним
GROUPS = {
    "settings.group_project": (Page(PROJECT, "Game"), Page(PROJECT, "Splash"), Page(PROJECT, "Quality"), Page(LINK, "build"),
                               Page(EMBED, "input"), Page(PROJECT, "Input"), Page(EMBED, "layers")),
    "settings.group_scene": (Page(SCENE, "PostProcessing", "post"), Page(SCENE, "Sky", "sky"), Page(SCENE, "LightProbes", "light_probes"),
                             Page(SCENE, "VolumetricFog", "fog")),
    "settings.group_tools": (Page(LINK, "ui"), Page(LINK, "shader"), Page(LINK, "animator"), Page(LINK, "profiler"), Page(LINK, "mixer")),
}


def words(page, tr):
    """По каким словам страница находится: название, поля, подсказки вроде «SSR»."""
    return " ".join([str(tr(page.title)), page.name, str(tr(f"{page.title}_words")), *(f"{field.name} {schema.label(field.name)}" for field in page.fields)]).casefold()


def find(name):
    """Страница по имени или None."""
    return next((page for pages in GROUPS.values() for page in pages if page.name == name), None)
