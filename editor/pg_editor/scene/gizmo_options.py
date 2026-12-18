"""Что показывать поверх сцены. Выбор помнится между запусками. Новая галочка = строка в KINDS."""
from PyQt6.QtCore import QObject, QSettings, pyqtSignal

KEY = "scene/gizmos_"
# галочка -> значки каких компонентов она прячет; пусто — это не значок, а часть окна
KINDS = {"lights": {"Light"}, "cameras": {"Camera", "VirtualCamera", "CameraPath"}, "splines": {"TerrainSpline"}, "sounds": {"AudioSource", "MusicZone", "ReverbZone"},
         "zones": {"LightZone", "VolumetricFog", "LightProbes", "ReflectionProbe", "Decal"}, "crowds": {"Crowd"},
         "colliders": {"WheelCollider"}, "navigation": set(), "outline": set(), "handles": set(), "names": set(), "axes": set(), "hints": set()}


class GizmoOptions(QObject):
    changed = pyqtSignal()

    def __init__(self, parent=None):
        super().__init__(parent)
        self.settings = QSettings("PG Engine", "Editor")
        self.values = {name: self.settings.value(KEY + name, True, type=bool) for name in ("all", "grid", *KINDS)}

    def set(self, name, on):
        if self.values[name] != on:
            self.values[name] = on
            self.settings.setValue(KEY + name, on)
            self.changed.emit()

    def set_kinds(self, on):
        """Поставить или снять все галочки списка. «Показать» включает и общую кнопку: иначе ничего бы не появилось."""
        if on:
            self.set("all", True)
        for name in KINDS:
            self.set(name, on)

    def shows(self, name):
        """Видно ли сейчас. Общая кнопка прячет всё, кроме сетки: у сетки кнопка своя."""
        return self.values[name] and (name == "grid" or self.values["all"])

    def hidden(self):
        """Компоненты, значки которых спрятаны."""
        return {component for name, components in KINDS.items() if not self.shows(name) for component in components}

    def clickable(self, entity):
        """Можно ли выбрать объект щелчком по значку: по невидимому нельзя."""
        return self.values["all"] and not self.hidden() & entity["components"].keys()
