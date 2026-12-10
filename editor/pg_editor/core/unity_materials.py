"""Материал Unity (.mat) -> наш .pgmat рядом с тем местом, где он лежал у Unity. Картинки копируются в проект."""
import json
from pathlib import Path
import re

from PyQt6.QtGui import QColor

from . import schema
from .unity_yaml import documents, link, number, parse, vector


def _table(props, name):
    return {k: v for item in props.get(name) or () if isinstance(item, dict) for k, v in item.items()}


def _hex(value):
    r, g, b, _a = vector(value, "rgba", 1.0)
    top = max(r, g, b, 1.0)                     # свечение бывает ярче единицы: цвет отдельно, сила отдельно
    return QColor.fromRgbF(*(max(0.0, c / top) for c in (r, g, b))).name(), top


def _graph_properties(shader):
    """Имена свойств, объявленных в Shader Graph (_MainColor…); None — шейдер не граф или не читается."""
    if shader is None or Path(shader).suffix.lower() != ".shadergraph":
        return None
    try:
        text = Path(shader).read_text(encoding="utf-8", errors="replace")
    except OSError:
        return None
    return set(re.findall(r'"m_(?:DefaultReferenceName|OverrideReferenceName)": "(_\w+)"', text))


class Materials:
    def __init__(self, files, bringer, project):
        self.files, self.bringer, self.project, self.done = files, bringer, Path(project), {}

    def make(self, guid):
        """Путь .pgmat внутри проекта; "" — материала нет или он не читается."""
        if guid not in self.done:
            self.done[guid] = self._make(guid) if guid else ""
        return self.done[guid]

    def of_model(self, model_guid):
        """Материалы частей модели из её .meta: {имя материала в модели: .pgmat}."""
        source = self.files.find(model_guid)
        meta = Path(f"{source}.meta") if source else None
        if meta is None or not meta.exists():
            return {}
        raw = parse(meta.read_text(encoding="utf-8", errors="replace"))
        importer = next((v for v in raw.values() if isinstance(v, dict)), {}) if isinstance(raw, dict) else {}
        result = {}
        for pair in importer.get("externalObjects") or []:
            first, second = pair.get("first") or {}, pair.get("second")
            if isinstance(first, dict) and "Material" in str(first.get("type")) and (made := self.make(link(second)[1])):
                result[str(first.get("name"))] = made
        return result

    def _make(self, guid):
        source = self.files.find(guid)
        if source is None or source.suffix.lower() != ".mat":
            return ""
        try:
            _kind, raw = next(iter(documents(source.read_text(encoding="utf-8", errors="replace"), ("21",)).values()))
        except (OSError, StopIteration):
            return ""
        values = self._values(raw)
        where = self.files.relative(source).with_suffix(".pgmat")
        target = self.project / where
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(json.dumps(schema.fill(values, schema.MATERIAL), ensure_ascii=False, indent=1), encoding="utf-8")
        return where.as_posix()

    def _values(self, raw):
        props = raw.get("m_SavedProperties") if isinstance(raw.get("m_SavedProperties"), dict) else {}
        pictures, floats, colors = _table(props, "m_TexEnvs"), _table(props, "m_Floats"), _table(props, "m_Colors")

        def picture(*names):
            for n in names:
                slot = pictures.get(n)
                if isinstance(slot, dict) and (g := link(slot.get("m_Texture"))[1]):
                    return self.bringer.bring(g), vector(slot.get("m_Scale"), "xy", 1.0)[0]
            return "", 1.0
        texture, tiling = picture("_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_MainTexture")
        normal, _ = picture("_BumpMap", "_NormalMap", "_Normal")
        shader = self.files.find(link(raw.get("m_Shader"))[1])
        used = _graph_properties(shader)            # у Shader Graph — только свойства, которые граф объявил: старые остаются в .mat зря
        tint = next((colors[n] for n in ("_BaseColor", "_Color", "_MainColor") if n in colors and (used is None or n in used)), {})
        color, _top = _hex(tint) if tint else ("#ffffff", 1)
        emission, power = _hex(colors.get("_EmissionColor")) if "_EmissionColor" in colors else ("#000000", 0)
        name = shader.stem.lower() if shader else ""
        style = "Toon" if "toon" in name or "cel" in name else "Unlit" if "unlit" in name else "Lit"
        # у Shader Graph листвы (её деревья WWT) вырезка — своим свойством _AlphaCutoff, а _AlphaClip выключен:
        # без него хвоя рисовалась квадратами. Сам граф (ветер, цвет по высоте) пока не переносится
        graph = shader is not None and shader.suffix.lower() == ".shadergraph" and "_AlphaCutoff" in floats
        clip = number(floats.get("_AlphaClip")) == 1 or graph
        blend = "Transparent" if number(floats.get("_Surface")) == 1 else "Cutout" if clip else "Opaque"
        cutoff = number(floats.get("_AlphaCutoff"), .5) if graph else number(floats.get("_Cutoff"), .5)
        return {"Style": style, "Color": color, "Texture": texture, "Tiling": tiling or 1.0, "NormalMap": normal, "Metallic": number(floats.get("_Metallic")),
                "Roughness": 1 - number(floats.get("_Smoothness", floats.get("_Glossiness")), .4), "Emission": emission,
                "EmissionPower": power if power > 0 and emission != "#000000" else 0, "Blend": blend, "Opacity": vector(tint, "rgba", 1.0)[3] if tint else 1.0,
                "Cutoff": cutoff, "TwoSided": number(floats.get("_Cull"), 2) == 0}
