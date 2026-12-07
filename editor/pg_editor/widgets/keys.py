"""Имя клавиши для управления игрой. По месту на клавиатуре: W остаётся W и в русской раскладке."""
from PyQt6.QtCore import Qt

# коды клавиш Linux (xkb); на них раскладка не влияет
_ROWS = {10: "1234567890", 24: "QWERTYUIOP", 38: "ASDFGHJKL", 52: "ZXCVBNM"}
_BY_CODE = {start + n: letter for start, row in _ROWS.items() for n, letter in enumerate(row)}
_BY_CODE |= {9: "Escape", 22: "Backspace", 23: "Tab", 36: "Enter", 37: "Control", 50: "Shift", 62: "Shift", 64: "Alt", 65: "Space",
             105: "Control", 108: "Alt", 111: "Up", 113: "Left", 114: "Right", 116: "Down"}
_BY_CODE |= {67 + n: f"F{n + 1}" for n in range(10)} | {95: "F11", 96: "F12"}
_BY_KEY = {Qt.Key.Key_Return: "Enter", Qt.Key.Key_Backtab: "Tab"}
_BUTTONS = {Qt.MouseButton.LeftButton: "Mouse/Left", Qt.MouseButton.RightButton: "Mouse/Right", Qt.MouseButton.MiddleButton: "Mouse/Middle"}


def key_name(event):
    """«Key/W» или None, если клавиша неизвестна."""
    name = _BY_CODE.get(event.nativeScanCode())
    if name is None:
        try:
            key = Qt.Key(event.key())
        except ValueError:
            return None
        name = _BY_KEY.get(key) or key.name.removeprefix("Key_")
    return f"Key/{name}" if name.isascii() and name != "unknown" else None


def latin_key(event):
    """Английская клавиша на этом месте, если сейчас другая раскладка; иначе None."""
    name = _BY_CODE.get(event.nativeScanCode())
    if event.key() < 0x80 or event.key() >= 0x01000000 or not name or len(name) != 1:
        return None                     # раскладка и так английская или это не буква
    return Qt.Key(ord(name))


def button_name(event):
    return _BUTTONS.get(event.button())
