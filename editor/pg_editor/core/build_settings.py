"""Профили сборки игры: ProjectSettings/Build.pgbuild. Что из файлов проекта едет в сборку."""
import json
import os
from pathlib import Path
import re

from . import layout, project_settings
from .document import write_file

FILE = "Build.pgbuild"
LINUX = "linux-x64"
WINDOWS = "win-x64"
TARGETS = (LINUX, WINDOWS)
TITLES = {LINUX: "Linux", WINDOWS: "Windows"}
SIZES = ((1280, 720), (1280, 800), (1920, 1080), (2560, 1440), (3840, 2160))
GAME = {"name": "", "company": "", "version": "1.0", "icon": ""}           # одно на все профили: окно «Настройки»
# профиль сборки; defines — Scripting Defines через «;»
PROFILE = {"title": "Linux", "target": LINUX, "folder": "", "scenes": [], "defines": "", "fullscreen": True, "width": 1920, "height": 1080, "vsync": True, "background": False, "protect": True,
           "graphics": ["Vulkan"], "auto_graphics": True, "strip": True}
# графический API движка игры (её просьба 10.12): у Linux — только Vulkan; Direct3D собирается и с Linux, а его шейдеры
# соберутся у игрока при первом запуске (компилятор шейдеров Direct3D есть только в Windows). OpenGL в Stride 4.4 нет.
GRAPHICS = {LINUX: ("Vulkan",), WINDOWS: ("Vulkan", "Direct3D11", "Direct3D12")}
# «Автоматически» (её просьба 10.12: «несколько бекендов под лучший результат»): в игру едут все API системы, игра берёт первый,
# который заведётся у игрока. Direct3D 11 у Stride самый проверенный, Direct3D 12 и Vulkan — запасные.
AUTO_GRAPHICS = {LINUX: ("Vulkan",), WINDOWS: ("Direct3D11", "Direct3D12", "Vulkan")}
ALL_GRAPHICS = ("Vulkan", "Direct3D11", "Direct3D12", "OpenGL")
DEFAULTS = {**GAME, **PROFILE}
# эти Defines движок ставит сам
EDITOR = "PG_EDITOR"
SYSTEM = {LINUX: "PG_LINUX", WINDOWS: "PG_WINDOWS"}
# это нужно, чтобы делать игру, а не чтобы играть
SOURCES = (".cs", ".blend", ".blend1", ".psd", ".kra", ".xcf", ".pgpanel", ".csproj", ".slnx")
WORKSHOP = ("Scripts", "Editor")


def load_profiles(project):
    """(профили, номер выбранного). Испорченный или отсутствующий файл — один обычный профиль."""
    try:
        raw = json.loads((layout.settings(project) / FILE).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        raw = {}
    raw = raw if isinstance(raw, dict) else {}
    many = raw.get("profiles")
    items = [profile for profile in many if isinstance(profile, dict)] if isinstance(many, list) else []
    result = []
    for item in items or [{} if "profiles" in raw else raw]:        # прежний файл — это сам профиль
        profile = _profile(project, item)
        result.append({**profile, "title": free_title(profile["title"], [profile["title"] for profile in result])})
    titles = [profile["title"] for profile in result]
    return result, titles.index(raw["active"]) if raw.get("active") in titles else 0


def _profile(project, raw):
    values = {key: raw[key] if type(raw.get(key)) is type(value) else value for key, value in PROFILE.items()}
    values["target"] = values["target"] if values["target"] in TARGETS else LINUX
    if isinstance(raw.get("graphics"), str):                       # прежний профиль: один API, выбранный руками
        values["graphics"], values["auto_graphics"] = [raw["graphics"]], False
    values["graphics"] = graphics_order(values)
    values["title"] = (values["title"].strip() if "title" in raw else "") or TITLES[values["target"]]
    values["folder"] = values["folder"] or str(layout.root(project) / "Build")
    values["defines"] = ";".join(defines(values["defines"]))
    known = all_scenes(project)
    chosen = [scene for scene in values["scenes"] if scene in known]
    return {**values, "scenes": chosen or known[:1]}


def graphics_order(values):
    """API этой сборки по порядку: первый — главный, следующие — запасные. Чужие системе выпадают; пусто — Vulkan."""
    allowed = GRAPHICS[values["target"]]
    if values.get("auto_graphics", True):
        return list(AUTO_GRAPHICS[values["target"]])
    chosen = [api for api in dict.fromkeys(values.get("graphics") or []) if api in allowed]
    return chosen or ["Vulkan"]


def save_profiles(project, profiles, active):
    write_file(layout.settings(project) / FILE, {"active": profiles[active]["title"], "profiles": profiles})


def game(project):
    """Название, автор, версия, значок."""
    values = project_settings.load(project)["Game"]
    return {field: values[field.title()] for field in GAME}


def load(project):
    """Всё для сборки: игра и выбранный профиль."""
    profiles, active = load_profiles(project)
    return {**game(project), **profiles[active]}


def free_title(title, taken):
    """«Демо», «Демо 2»…: у каждого профиля своя папка сборки, поэтому названия разные."""
    number = 2
    result = title
    while result in taken:
        result, number = f"{title} {number}", number + 1
    return result


def defines(text):
    """Scripting Defines списком. Что не годится в имена, пропускаем."""
    return list(dict.fromkeys(part for part in re.split(r"[;,\s]+", text) if re.fullmatch(r"[^\W\d]\w*", part)))


def all_scenes(project):
    project = Path(project)
    return sorted(file.relative_to(project).as_posix() for file in files(project) if file.suffix == ".pgscene")


def files(project):
    """Все файлы проекта, которые нужны игре."""
    for folder, inner, names in os.walk(project):
        top = Path(folder) == Path(project)
        inner[:] = sorted(text for text in inner if not text.startswith(".") and not (top and text in WORKSHOP))
        yield from (Path(folder) / name for name in sorted(names) if not name.startswith(".") and not name.lower().endswith(SOURCES))


def safe_name(name):
    """Имя, которое годится для файла на любой системе."""
    return "".join(character if character.isalnum() or character in " -_" else "_" for character in name).strip() or "Game"


def place(values):
    """Куда ляжет сборка: «Моя игра Linux», «Моя игра Демо»."""
    return Path(values["folder"]) / f"{safe_name(values['name'])} {safe_name(values['title'])}"


def scene_name(path):
    """Имя для Scenes.Load."""
    return Path(path).stem


def is_ours(folder):
    """Это прошлая сборка: её можно заменить. Чужую папку трогать нельзя."""
    folder = Path(folder)
    return not folder.exists() or not any(folder.iterdir()) or any((folder / "Data" / file_name).is_file() for file_name in ("Game.json", "Game.pgpack")) and (folder / "Engine/PG.EditorHost.dll").is_file()
