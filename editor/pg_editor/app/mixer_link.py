"""Связывает окно «Микшер» (оно на C#: engine/src/PG.Editor/Mixer) с редактором: какие группы показать, что с ними
сделать, и насколько громко сейчас в идущей игре. Сами группы — в документе (раздел «mixer», core/audio_mixer.py):
правки отменяются Ctrl+Z. Команды для окна — app/remote_mixer.py."""
from PyQt6.QtCore import QEvent, QObject, QTimer, pyqtSignal

from ..core import audio_mixer as mix
from ..kit import tr
from .window_place import WindowPlace


class MixerLink(QObject):
    changed = pyqtSignal()              # группы или громкость сейчас поменялись: окну — спросить

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.session = None
        self.levels = {}                # группа -> насколько громко сейчас (0…1 и выше — перегруз)
        self.host = WindowPlace()
        self.host.installEventFilter(self)
        doc.changed.connect(lambda section, _ids: section == "mixer" and self.refresh())
        doc.loaded.connect(self.refresh)

    def refresh(self):
        self.changed.emit()

    def eventFilter(self, _watched, event):
        """Вкладку «Микшер» открыли или закрыли: игра шлёт уровни громкости, только пока она открыта."""
        if event.type() in (QEvent.Type.Show, QEvent.Type.Hide):
            QTimer.singleShot(0, self._ask)
        return False

    # --- полоски громкости ----------------------------------------------------------------
    def use(self, session):
        """Игра запустилась; None — остановилась."""
        if session is self.session:
            return
        self.session = session
        self._levels({"levels": {}})
        if session:
            session.levels.connect(self._levels)
            session.ready.connect(lambda _device: QTimer.singleShot(0, self._ask))

    def _ask(self):
        if self.session:
            self.session.send(type="sound", meters=self.host.isVisible())

    def _levels(self, message):
        self.levels = dict(message["levels"])
        self.changed.emit()

    def level(self, name):
        return self.levels.get(name, 0.0)

    # --- что показать -------------------------------------------------------------------------
    def state(self):
        """Группы по порядку: громкость, кнопки, включённые эффекты с ручками и пункты меню «＋»."""
        groups = self.doc.data["mixer"]
        return {"groups": [self._group(name, groups) for name in mix.names(groups)]}

    def _group(self, name, groups):
        g = groups[name]
        others = [n for n in mix.names(groups) if n not in (name, mix.MASTER)]
        shown = [effect for effect in mix.EFFECTS if mix.is_on(g, effect)]
        effects = [{"name": effect, "title": str(tr(f"mixer.{effect}")),
                    "knobs": [{"field": field, "low": low, "high": high, "usual": usual, "value": g[field], "tip": str(tr(f"mixer.{field}"))}
                              for field, low, high, usual in mix.EFFECTS[effect]]} for effect in shown]
        menu = [{"effect": effect, "title": str(tr(f"mixer.{effect}")), "on": effect in shown} for effect in mix.EFFECTS]
        return {"name": name, "master": name == mix.MASTER, "volume": g["volume"], "mute": g["mute"], "solo": g["solo"], "zones": g["zones"],
                "duck_by": g["duck_by"], "others": others, "effects": effects, "menu": menu}

    # --- что сделать --------------------------------------------------------------------------
    def change(self, name, values, merge=None):
        if name in self.doc.data["mixer"]:
            mix.change(self.doc, name, values, ("mixer", name, merge) if merge else None)

    def turn(self, name, effect, on):
        """Включить эффект с обычными значениями или выключить."""
        groups = self.doc.data["mixer"]
        if effect == "duck":
            others = [n for n in mix.names(groups) if n not in (name, mix.MASTER)]
            return self.change(name, {"duck_by": ("Voice" if "Voice" in others else others[0]) if on and others else ""})
        fields = mix.EFFECTS[effect]
        self.change(name, {f: usual for f, _l, _h, usual in fields} if on else {fields[0][0]: 0.0})
