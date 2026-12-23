"""Разрешение окна «Игра»: выпадающий список и память выбора между запусками (её 16.12: «заебало не запоминать разрешение»)."""
import os

from PyQt6.QtCore import QSettings, Qt
from PyQt6.QtWidgets import QComboBox

from ..kit import call, tr

# название -> (ширина, высота); None — по размеру окна
SCREENS = {"free": None, "Steam Deck 1280×800": (1280, 800), "HD 1280×720": (1280, 720), "Full HD 1920×1080": (1920, 1080),
           "2K 2560×1440": (2560, 1440), "Android 2400×1080": (2400, 1080)}
KEY = "game/screen"


def screen_rate(screen, highest):
    """Сколько кадров в секунду показывает экран. PG_SCREEN_RATE — для замеров без окна: там экран всегда 60 (23.12)."""
    told = int(os.environ.get("PG_SCREEN_RATE", "0"))
    if told > 0:
        return told
    if screen and screen.refreshRate() > 1:
        return round(screen.refreshRate())
    return highest


class ScreenChoice(QComboBox):
    """Список разрешений. size — выбранное (ширина, высота) или None — по размеру окна."""

    def __init__(self, parent, chosen):
        super().__init__(parent)
        for name in SCREENS:
            (call(self.addItem, tr("play.free"), name) if name == "free" else self.addItem(name, name))
        self.setFocusPolicy(Qt.FocusPolicy.NoFocus)     # клавиши должны оставаться у игры
        remembered = QSettings("PG Engine", "Editor").value(KEY, "free")
        self.name = remembered if remembered in SCREENS else "free"
        self.setCurrentIndex(self.findData(self.name))
        self.activated.connect(lambda row: chosen(self.itemData(row)))

    @property
    def size(self):
        return SCREENS[self.name]

    def use_size(self, width, height):
        """Разрешение, которое выбрали в меню игры: из списка, а если в нём такого нет — добавить."""
        name = next((key for key, size in SCREENS.items() if size == (width, height)), f"{width}×{height}")
        if name not in SCREENS:
            SCREENS[name] = (width, height)
            self.addItem(name, name)
        self.use(name)
        return name

    def use(self, name):
        """Выбрать и запомнить."""
        self.name = name
        self.setCurrentIndex(self.findData(name))
        QSettings("PG Engine", "Editor").setValue(KEY, name)
