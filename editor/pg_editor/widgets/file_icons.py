"""Иконки файлов проекта. Новый вид файла = строка в BY_SUFFIX."""
from pathlib import Path

from PyQt6.QtCore import QFileInfo
from PyQt6.QtWidgets import QFileIconProvider

from .icons import picture

BY_SUFFIX = {"pgscene": "scene", "pgprefab": "prefab", "cs": "script", "pgmat": "material", "pgshader": "sparkle", "pgsl": "sparkle", "pgvfx": "sparkle", "pgtimeline": "record", "pgdata": "data", "anim": "animation", "controller": "hero", "pgcontroller": "hero", "pganim": "animation",
             **dict.fromkeys(("png", "jpg", "jpeg", "webp", "svg"), "image"),
             **dict.fromkeys(("wav", "ogg", "mp3", "flac"), "audio"),
             **dict.fromkeys(("glb", "gltf", "fbx", "blend", "obj"), "mesh")}


COLORS = {"folder": "#d9a94a", "script": "#6cbf6c", "scene": "#5c9ded", "prefab": "#5c9ded", "animation": "#45b8ac", "hero": "#b07ee0", "material": "#e8925a", "data": "#d9c84a"}


class FileIcons(QFileIconProvider):
    def __init__(self, thumbnails=None):
        super().__init__()
        self.cache = {}
        self.thumbnails = thumbnails

    def icon(self, info):
        if not isinstance(info, QFileInfo):     # Qt спрашивает ещё и про «Компьютер», «Корзину»…
            return super().icon(info)
        if self.thumbnails and (small := self.thumbnails.icon(info)):
            return small
        name = ("folder_full" if self._has_files(info) else "folder") if info.isDir() else BY_SUFFIX.get(info.suffix().lower(), "file")
        if name not in self.cache:
            self.cache[name] = picture(name, COLORS.get(name, COLORS["folder"] if name == "folder_full" else "text"))
        return self.cache[name]

    @staticmethod
    def _has_files(info):
        """В папке что-то есть, кроме паспортов (.meta) и скрытого: тогда значок с листами, пустая — пустая."""
        try:
            return any(not path.name.startswith(".") and not path.name.endswith(".meta") for path in Path(info.filePath()).iterdir())
        except OSError:
            return False
