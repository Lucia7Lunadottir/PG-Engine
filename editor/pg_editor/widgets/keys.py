"""Имя клавиши для управления игрой. По месту на клавиатуре: W остаётся W и в русской раскладке."""
from PyQt6.QtCore import Qt

# коды клавиш Linux (xkb); на них раскладка не влияет
_ROWS = {10: "1234567890", 24: "QWERTYUIOP", 38: "ASDFGHJKL", 52: "ZXCVBNM"}
_BY_CODE = {start + index: letter for start, row in _ROWS.items() for index, letter in enumerate(row)}
_BY_CODE |= {9: "Escape", 22: "Backspace", 23: "Tab", 36: "Enter", 37: "Control", 50: "Shift", 62: "Shift", 64: "Alt", 65: "Space",
             105: "Control", 108: "Alt", 111: "Up", 113: "Left", 114: "Right", 116: "Down"}
_BY_CODE |= {67 + step: f"F{step + 1}" for step in range(10)} | {95: "F11", 96: "F12"}
_BY_CODE |= {20: "Minus", 21: "Equal", 34: "BracketLeft", 35: "BracketRight", 51: "Backslash", 47: "Semicolon", 48: "Apostrophe", 49: "QuoteLeft",
             59: "Comma", 60: "Period", 61: "Slash", 66: "CapsLock", 118: "Insert", 110: "Home", 112: "PageUp", 119: "Delete", 115: "End",
             117: "PageDown", 107: "PrintScreen", 78: "ScrollLock", 127: "Pause", 77: "NumLock", 135: "Menu", 133: "Super", 134: "Super",
             90: "Numpad0", 87: "Numpad1", 88: "Numpad2", 89: "Numpad3", 83: "Numpad4", 84: "Numpad5", 85: "Numpad6", 79: "Numpad7",
             80: "Numpad8", 81: "Numpad9", 91: "NumpadPeriod", 106: "NumpadDivide", 63: "NumpadMultiply", 82: "NumpadMinus",
             86: "NumpadPlus", 104: "NumpadEnter"}
_BY_CODE |= {191 + step: f"F{step + 13}" for step in range(12)}
_BY_KEY = {Qt.Key.Key_Return: "Enter", Qt.Key.Key_Backtab: "Tab"}
_BUTTONS = {Qt.MouseButton.LeftButton: "Mouse/Left", Qt.MouseButton.RightButton: "Mouse/Right", Qt.MouseButton.MiddleButton: "Mouse/Middle",
            Qt.MouseButton.BackButton: "Mouse/Back", Qt.MouseButton.ForwardButton: "Mouse/Forward"}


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
