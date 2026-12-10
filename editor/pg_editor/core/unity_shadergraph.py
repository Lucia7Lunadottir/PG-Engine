"""Что материалу нужно знать о Shader Graph из Unity, не переводя сам граф (её деревья и трава WWT, 10.12).

Сам граф (ветер, цвет по высоте) пока не переносится. Но настройки цели графа решают, как рисовать: вырезать ли дырки
по прозрачности (Alpha Clip) и с каким порогом, рисовать ли обе стороны (Render Face = Both), прозрачный ли он. Без этого
хвоя и трава WWT рисовались белыми квадратами. И какие свойства граф объявил: старые цвета остаются в .mat зря."""
from dataclasses import dataclass, field
import json
from pathlib import Path
import re

BOTH_FACES, TRANSPARENT = 0, 1          # RenderFace.Both и SurfaceType.Transparent в URP


@dataclass(frozen=True)
class UnityShaderGraph:
    properties: frozenset = field(default_factory=frozenset)     # _MainColor, _AlphaCutoff…
    alpha_clip: bool = False
    threshold: float = .5               # порог в самом графе, если не задан свойством
    smoothness: float = .5              # гладкость в самом графе (у листвы WWT — 0: матовая, без блика неба)
    metallic: float = 0
    two_sided: bool = False
    transparent: bool = False

    @classmethod
    def read(cls, path):
        """None — не граф или не читается."""
        if path is None or Path(path).suffix.lower() != ".shadergraph":
            return None
        try:
            text = Path(path).read_text(encoding="utf-8", errors="replace")
        except OSError:
            return None
        objects = _objects(text)
        return cls(frozenset(re.findall(r'"m_(?:DefaultReferenceName|OverrideReferenceName)": "(_\w+)"', text)),
                   '"m_AlphaClip": true' in text, *(_slot(objects, n, usual) for n, usual in (("AlphaClipThreshold", .5), ("Smoothness", .5), ("Metallic", 0))),
                   _number(text, "m_RenderFace", 2) == BOTH_FACES, _number(text, "m_SurfaceType", 0) == TRANSPARENT)

    def cutoff(self, floats, number):
        """Порог вырезки: свойство _AlphaCutoff, если граф его объявил, иначе число в узле графа."""
        return self._own(floats, number, "_AlphaCutoff", self.threshold)

    def roughness(self, floats, number):
        return 1 - self._own(floats, number, "_Smoothness", self.smoothness)

    def metal(self, floats, number):
        return self._own(floats, number, "_Metallic", self.metallic)

    def _own(self, floats, number, name, in_graph):
        """Свойство материала, если граф его объявил; иначе число в узле графа — в .mat оно бывает старым."""
        return number(floats.get(name), in_graph) if name in self.properties else in_graph


def _number(text, key, usual):
    found = re.search(rf'"{key}": (-?\d+)', text)
    return int(found.group(1)) if found else usual


def _objects(text):
    """Файл графа — JSON-объекты подряд через пустую строку: {номер объекта: объект}."""
    found = {}
    for chunk in text.split("\n\n"):
        try:
            item = json.loads(chunk)
        except ValueError:
            continue
        if isinstance(item, dict) and "m_ObjectId" in item:
            found[item["m_ObjectId"]] = item
    return found


def _slot(objects, name, usual):
    """Число во входе Surface (блок SurfaceDescription.Smoothness → его слот → m_Value). Провод к нему — не число: usual."""
    block = next((o for o in objects.values() if o.get("m_Name") == f"SurfaceDescription.{name}"), None)
    slots = [objects.get(s.get("m_Id"), {}) for s in (block or {}).get("m_Slots", [])]
    value = slots[0].get("m_Value") if slots else None
    return float(value) if isinstance(value, (int, float)) else usual
