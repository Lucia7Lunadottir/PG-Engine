"""Список проектов лаунчера: какие папки открывали и когда. Хранится у пользователя, а не в проекте:
~/.local/share/pg-engine/projects.json — [{"path": корень проекта, "opened": время, "starred": избранный}]."""
import json
import os
from pathlib import Path
import time

from ..core import layout


def _store():
    base = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local" / "share")
    return base / "pg-engine" / "projects.json"


class Project:
    def __init__(self, path, opened, starred=False):
        self.path = Path(path)
        self.opened = float(opened)
        self.starred = bool(starred)

    @property
    def name(self):
        return self.path.name

    @property
    def exists(self):
        return self.path.is_dir()

    @property
    def icon(self):
        """Значок игры из её настроек (окно «Настройки» → Game → Icon) или None."""
        try:
            from ..core import build_settings
            name = build_settings.game(layout.content(self.path)).get("icon") if self.exists else ""
        except (OSError, ValueError, KeyError, TypeError):
            return None
        found = layout.content(self.path) / name if name else None
        return found if found and found.is_file() else None

    @property
    def changed(self):
        """Когда в проекте последний раз что-то сохраняли: по папке настроек и сценам."""
        try:
            return max(p.stat().st_mtime for p in (self.path, self.path / layout.SETTINGS) if p.exists())
        except ValueError:
            return 0.0


class ProjectList:
    def __init__(self, store=None):
        self.store = Path(store) if store else _store()
        self.items = self._read()

    def _read(self):
        try:
            raw = json.loads(self.store.read_text(encoding="utf-8"))
            return [Project(item["path"], item.get("opened", 0), item.get("starred", False)) for item in raw if isinstance(item, dict) and "path" in item]
        except (OSError, ValueError, TypeError):
            return []           # файла нет или он испорчен: список начнётся заново

    def _write(self):
        try:
            self.store.parent.mkdir(parents=True, exist_ok=True)
            data = [{"path": str(p.path), "opened": p.opened, **({"starred": True} if p.starred else {})} for p in self.items]
            self.store.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
        except OSError:
            pass                # без списка лаунчер всё равно откроет проект

    @staticmethod
    def root_of(folder):
        """Выбрали Assets или сам корень — в списке всегда корень."""
        return layout.root(layout.content(folder))

    def touch(self, folder):
        """Проект открыли: наверх списка."""
        path = self.root_of(folder)
        starred = any(p.starred for p in self.items if p.path == path)
        self.items = [Project(path, time.time(), starred)] + [p for p in self.items if p.path != path]
        self._write()

    def remove(self, folder):
        """Только из списка: файлы проекта не трогаем."""
        path = Path(folder)
        self.items = [p for p in self.items if p.path != path]
        self._write()

    def star(self, folder):
        """В избранные и обратно: избранные всегда сверху."""
        for p in self.items:
            if p.path == Path(folder):
                p.starred = not p.starred
        self._write()

    def sorted(self):
        return sorted(self.items, key=lambda p: (not p.starred, -p.opened))
