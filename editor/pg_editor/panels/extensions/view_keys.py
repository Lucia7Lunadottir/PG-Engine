"""Клавиши окна на C#, показанного картинкой (ExtensionView): какие из них окно берёт себе, а какие остаются редактору."""
from PyQt6.QtCore import Qt

from ...widgets.keys import latin_key

KEYS = {Qt.Key.Key_Left: "Left", Qt.Key.Key_Right: "Right", Qt.Key.Key_Home: "Home", Qt.Key.Key_End: "End", Qt.Key.Key_Backspace: "Backspace",
        Qt.Key.Key_Delete: "Delete", Qt.Key.Key_Return: "Enter", Qt.Key.Key_Enter: "Enter", Qt.Key.Key_Escape: "Escape",
        Qt.Key.Key_Up: "Up", Qt.Key.Key_Down: "Down", Qt.Key.Key_F2: "F2", Qt.Key.Key_F9: "F9"}


def held_keys(event):
    """Зажатые Ctrl, Shift, Alt — окну на C#: события мыши, колеса и клавиш знают о них (ctrlKey, shiftKey, altKey)."""
    held = event.modifiers()
    mods = Qt.KeyboardModifier
    return {"ctrl": bool(held & mods.ControlModifier), "shift": bool(held & mods.ShiftModifier), "alt": bool(held & mods.AltModifier)}


class WindowKeys:
    """own — окно само слушает Ctrl+Z, Ctrl+D и пробел (у Timeline своя отмена); typing — в окне сейчас печатают
    в поле ввода (поиск, переименование): об этом говорит само окно с каждой картинкой; wanted — клавиши, которые
    в этом окне значат своё («Delete» — удалить ключ, а не объект сцены; «f» — показать кривую целиком)."""

    def __init__(self):
        self.own = False
        self.typing = False
        self.wanted = frozenset()

    def wants(self, event):
        """Клавиша из wanted: окно берёт её себе вместо клавиши редактора. Без Ctrl и Alt — по имени («Delete», «f»);
        с Ctrl — записанная как «ctrl+c» (у «Проекта» свои копировать и вставить: файлы, а не объекты сцены)."""
        held = event.modifiers() & (Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.AltModifier)
        if held == Qt.KeyboardModifier.ControlModifier:
            return self.ctrl_key(event) is not None
        name = KEYS.get(event.key()) or event.text().lower()
        return not held and name in self.wanted

    def ctrl_key(self, event):
        """Буква клавиши с Ctrl, если окно её ждёт («ctrl+c» в wanted), по месту на клавиатуре: Ctrl+С в русской раскладке — тоже «c»."""
        key = latin_key(event) or event.key()
        letter = chr(key).lower() if 0x41 <= int(key) <= 0x5a else ""
        return letter if letter and f"ctrl+{letter}" in self.wanted else None

    @staticmethod
    def own_key(event):
        """Клавиша, которую окно со своей отменой берёт себе: её имя для окна или None."""
        ctrl = bool(event.modifiers() & Qt.KeyboardModifier.ControlModifier)
        if event.key() == Qt.Key.Key_Space:
            return "Space"
        return {Qt.Key.Key_Z: "z", Qt.Key.Key_D: "d"}.get(event.key()) if ctrl else None

    def typed_here(self, event):
        """Клавиша — для поля, в котором печатают: буква, Delete, стрелка… Без Ctrl и Alt — те остаются редактору.
        Иначе W, E, R в поиске «Иерархии» переключали бы инструменты сцены, а Delete удалял бы объект."""
        held = event.modifiers() & (Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.AltModifier)
        return self.typing and not held and (event.key() in KEYS or bool(event.text()))

    def takes(self, event):
        """Забрать ли клавишу у меню редактора (ShortcutOverride)."""
        return (self.own and self.own_key(event) is not None) or self.typed_here(event) or self.wants(event)

    def message(self, event):
        """Что сказать окну о нажатой клавише: особые (стрелки, Enter…) — по имени, буквы — текстом; None — клавиша не для окна."""
        if self.own and (own := self.own_key(event)) is not None:
            return {"type": "key", "key": own, **held_keys(event)}
        if event.modifiers() & Qt.KeyboardModifier.ControlModifier and (letter := self.ctrl_key(event)) is not None:
            return {"type": "key", "key": letter, **held_keys(event)}
        if event.key() in KEYS:
            return {"type": "key", "key": KEYS[event.key()], **held_keys(event)}
        if event.text() and event.text().isprintable():
            return {"type": "text", "text": event.text(), **held_keys(event)}
        return None
