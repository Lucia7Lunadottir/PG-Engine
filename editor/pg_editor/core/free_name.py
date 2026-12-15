"""Имя для нового файла или папки, которого ещё нет."""
from pathlib import Path


def free_path(folder, name, suffix=""):
    """«Папка», «Папка 2», «Папка 3»…"""
    path = Path(folder) / f"{name}{suffix}"
    number = 2
    while path.exists():
        path, number = Path(folder) / f"{name} {number}{suffix}", number + 1
    return path
