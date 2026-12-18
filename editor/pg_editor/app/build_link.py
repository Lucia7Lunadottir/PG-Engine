"""Связывает окно «Сборка игры» (оно на C#: engine/src/PG.Editor/Build) с редактором: профили сборки, выбранный профиль,
ход сборки — и что окну показать. Что делать с профилями (сохранить, собрать) решает app/build.py; правила профиля —
core/build_settings.py. Команды для окна — app/remote_build.py."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import build_settings
from ..kit import tr

BOXES = ("fullscreen", "background", "vsync", "protect", "strip")       # галочки профиля, по порядку в окне


class BuildLink(QObject):
    changed = pyqtSignal(list, int)         # профили, номер выбранного: сохранить
    build_wanted = pyqtSignal(bool)         # запустить потом?
    stop_wanted = pyqtSignal()
    folder_wanted = pyqtSignal()
    settings_wanted = pyqtSignal()          # название, значок, версия
    shown_changed = pyqtSignal()            # окну на C# — перечитать

    def __init__(self, profiles, active, game, known):
        """game — название, автор, версия, значок; known — все сцены проекта."""
        super().__init__()
        self.profiles = [dict(profile) for profile in profiles]
        self.active = active
        self.game = game
        self.known = known
        self.busy = False
        self.status = ""
        self.part = 0.0
        self.counts = None                  # табличка сборки шейдеров; None — её не показывать

    @property
    def values(self):
        """Всё для сборки: игра и выбранный профиль."""
        return {**self.game, **self.profiles[self.active]}

    def _told(self, save=True):
        if save:
            self.changed.emit(self.profiles, self.active)
        self.shown_changed.emit()

    # --- что показано ----------------------------------------------------------------------------
    def show_game(self, game):
        self.game = game
        self._told(save=False)

    def state(self):
        """Что показывает окно: всё, от чего зависит форма (form), и ход сборки (progress)."""
        values = self.values
        ready = bool(values["scenes"]) and not self.busy
        first = next(iter(values["scenes"]), None)
        scenes = [{"name": name, "on": name in values["scenes"], "first": name == first}
                  for name in [*values["scenes"], *(scene_name for scene_name in self.known if scene_name not in values["scenes"])]]
        form = {"about": "   ·   ".join(text for text in (self.game["name"], self.game["version"], self.game["company"]) if text),
                "profiles": [profile["title"] for profile in self.profiles], "active": self.active,
                "targets": [[target, str(tr(f"build.{target}"))] for target in build_settings.TARGETS], "target": values["target"],
                "folder": values["folder"], "defines": values["defines"],
                "sizes": [list(size) for size in build_settings.SIZES], "size": [values["width"], values["height"]],
                "boxes": [{"key": key, "title": str(tr(f"build.{key}")), "tip": str(tr(f"build.{key}_tip")), "on": bool(values[key])} for key in BOXES],
                "graphics": self._graphics(values), "scenes": scenes}
        progress = {"busy": self.busy, "status": self.status, "part": self.part, "shaders": self.counts, "can_build": ready,
                    "can_run": ready and values["target"] == build_settings.LINUX, "can_open": not self.busy and build_settings.place(values).is_dir()}
        return {"form": form, "progress": progress}

    @staticmethod
    def _graphics(values):
        """Графические API: выбранные по порядку, остальные ниже без галочки; чужие для этой системы — серые с подсказкой."""
        chosen = build_settings.graphics_order(values)
        rest = [api for api in build_settings.ALL_GRAPHICS if api not in chosen]
        allowed = build_settings.GRAPHICS[values["target"]]
        items = [{"key": api, "title": str(tr(f"build.graphics_{api}")), "on": api in chosen, "enabled": api in allowed,
                  "tip": str(tr(f"build.graphics_hint_{api}"))} for api in [*chosen, *rest]]
        return {"auto": bool(values.get("auto_graphics", True)), "items": items,
                "order": f"{tr('build.graphics_order')} {' → '.join(chosen) or 'Vulkan'}"}

    # --- правки --------------------------------------------------------------------------------
    def edit(self, values):
        """Поменять поля выбранного профиля. Всё приводится к правилам: Defines чистятся, графические API — только те, что есть у системы."""
        old = self.profiles[self.active]
        new = {**old, **{key: value for key, value in values.items() if key in build_settings.PROFILE and key != "title"}}
        new["folder"] = str(new["folder"]).strip() or old["folder"]
        new["defines"] = ";".join(build_settings.defines(str(new["defines"])))
        new["scenes"] = [name for name in new["scenes"] if name in self.known]
        new["target"] = new["target"] if new["target"] in build_settings.TARGETS else old["target"]
        new["graphics"] = build_settings.graphics_order({"target": new["target"], "graphics": list(new["graphics"]), "auto_graphics": bool(new["auto_graphics"])})
        self.profiles[self.active] = new
        self.status = "" if not self.busy else self.status
        self._told()

    def choose(self, index):
        if 0 <= index < len(self.profiles):
            self.active = index
            self._told()

    def _titles(self, but=-1):
        return [profile["title"] for index, profile in enumerate(self.profiles) if index != but]

    def add(self):
        """Новый профиль — копия выбранного; дальше живёт сам по себе."""
        self.profiles.append({**self.profiles[self.active], "title": build_settings.free_title(str(tr("build.profile_new")), self._titles())})
        self.active = len(self.profiles) - 1
        self._told()

    def remove(self):
        if len(self.profiles) > 1:              # последний не убрать
            del self.profiles[self.active]
            self.active = min(self.active, len(self.profiles) - 1)
            self._told()

    def rename(self, index, title):
        """Одинаковые названия легли бы в одну папку: занятое получает номер."""
        if 0 <= index < len(self.profiles):
            old = self.profiles[index]
            self.profiles[index] = {**old, "title": build_settings.free_title(str(title).strip() or old["title"], self._titles(index))}
            self._told()

    # --- что происходит --------------------------------------------------------------------------
    def show_state(self, busy):
        self.busy = busy
        self._told(save=False)

    def show_step(self, key, part):
        if key in ("scripts", "engine"):        # новая сборка; после конца итог остаётся виден
            self.counts = None
        self.busy = True
        self.status = str(tr(f"build.step_{key}"))
        self.part = part
        self._told(save=False)

    def show_shaders(self, counts):
        self.counts = dict(counts)
        self._told(save=False)

    def show_end(self, text):
        self.busy = False
        self.status = text
        self._told(save=False)
