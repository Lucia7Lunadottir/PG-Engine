"""
Что за картинка, для превью в «Свойствах» (её 14.12: «у текстур нет превью»): размер в точках, вес файла, есть ли прозрачность,
и какой она будет в игре, если в настройках стоит MaxSize меньше (движок берёт уменьшенную вдвое копию, пока не влезет).
"""
from pathlib import Path

from PyQt6.QtGui import QImageReader


def info(path):
    """{"width", "height", "bytes", "alpha"}; файла нет или он не картинка — None."""
    reader = QImageReader(str(path))
    size = reader.size()
    if not size.isValid():
        return None
    image = reader.read()
    return {"width": size.width(), "height": size.height(), "bytes": Path(path).stat().st_size,
            "alpha": not image.isNull() and image.hasAlphaChannel()}


def in_game(width, height, max_size):
    """Размер в игре: как TextureLoader — пополам, пока большая сторона больше MaxSize."""
    while max(width, height) > max_size and max(width, height) > 1:
        width = max(1, width // 2)
        height = max(1, height // 2)
    return width, height


def line(found, max_size):
    """Строка под превью: «1024 × 512 · 340 КБ · прозрачность · в игре 256 × 128»."""
    parts = [f"{found['width']} × {found['height']}", f"{max(1, found['bytes'] // 1024)} KB"]
    if found["alpha"]:
        parts.append("alpha")
    shown = in_game(found["width"], found["height"], max_size)
    if shown != (found["width"], found["height"]):
        parts.append(f"→ {shown[0]} × {shown[1]}")
    return " · ".join(parts)
