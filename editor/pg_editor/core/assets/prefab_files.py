"""Префабы на диске: <проект>/Prefabs/*.pgprefab. Пишутся вместе со сценой."""
import json
from pathlib import Path

from .. import prefabs
from ..document import write_file
from ..sections import SECTIONS

SUFFIX = ".pgprefab"
FOLDER = "Prefabs"
FORMAT = 1


def parse(text):
    """Содержимое файла -> проверенный образец. ValueError, если файл испорчен."""
    raw = json.loads(text)
    if not isinstance(raw, dict) or raw.get("format") != FORMAT:
        raise ValueError("unknown prefab format")
    content = {"root": raw.get("root"), "items": raw.get("items")}
    holder = {"prefab": content}
    try:
        SECTIONS["prefabs"].repair(holder)
    except (KeyError, TypeError, AttributeError) as error:
        raise ValueError(f"bad prefab: {error!r}") from error
    return holder["prefab"]


class PrefabFiles:
    def __init__(self):
        self.project = None
        self.on_disk = {}

    def open_project(self, folder):
        self.project = Path(folder)
        self.on_disk = {}

    def key(self, path):
        """Имя префаба внутри проекта: Prefabs/Tree.pgprefab."""
        return Path(path).resolve().relative_to(self.project.resolve()).as_posix()

    def free_key(self, name, taken):
        safe = "".join(character for character in name if character.isalnum() or character in " -_").strip() or "Prefab"
        number = 1
        key = f"{FOLDER}/{safe}{SUFFIX}"
        while key in taken or (self.project / key).exists():
            number += 1
            key = f"{FOLDER}/{safe} {number}{SUFFIX}"
        return key

    def read(self, key):
        content = parse((self.project / key).read_text(encoding="utf-8"))
        self.on_disk[key] = content
        return content

    def write(self, key, content):
        path = self.project / key
        path.parent.mkdir(parents=True, exist_ok=True)
        write_file(path, {"format": FORMAT, **content})
        self.on_disk[key] = content

    def save(self, doc):
        """Записать только то, что изменилось."""
        if self.project:
            for key, content in doc.data["prefabs"].items():
                if self.on_disk.get(key) != content:
                    self.write(key, content)

    def refresh(self, doc):
        """Сцена открыта: подтянуть префабы, изменённые в других сценах. Возвращает ошибки."""
        errors = []
        for key in list(doc.data["prefabs"]) if self.project else ():
            try:
                content = self.read(key)
            except (OSError, ValueError) as error:
                errors.append(f"{key}: {error}")
                self.on_disk[key] = doc.data["prefabs"][key]   # чужой испорченный файл не затираем
                continue
            if content != doc.data["prefabs"][key]:
                prefabs.update(doc, key, content)
        return errors
