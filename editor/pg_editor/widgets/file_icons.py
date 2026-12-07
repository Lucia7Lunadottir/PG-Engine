"""Иконки файлов проекта. Новый вид файла = строка в BY_SUFFIX."""
from PyQt6.QtCore import QFileInfo
from PyQt6.QtWidgets import QFileIconProvider

from .icons import icon

BY_SUFFIX = {"pgscene": "scene", "pgprefab": "prefab", "cs": "script", "pgmat": "material",
             **dict.fromkeys(("png", "jpg", "jpeg", "webp", "svg"), "image"),
             **dict.fromkeys(("wav", "ogg", "mp3", "flac"), "audio"),
             **dict.fromkeys(("glb", "gltf", "fbx", "blend", "obj"), "scene")}


class FileIcons(QFileIconProvider):
    def __init__(self):
        super().__init__()
        self.cache = {}

    def icon(self, info):
        if not isinstance(info, QFileInfo):     # Qt спрашивает ещё и про «Компьютер», «Корзину»…
            return super().icon(info)
        name = "folder" if info.isDir() else BY_SUFFIX.get(info.suffix().lower(), "file")
        if name not in self.cache:
            self.cache[name] = icon(name)
        return self.cache[name]
