"""Пороги LOD из Unity → настройки нашей модели (LodMode = Screen, Lod0…Lod3 в процентах; движок — LodScreens.cs).

Откуда Unity их берёт: у модели FBX — из её .meta (lODScreenPercentages: 0.25, 0.125, 0.01 у деревьев WWT), у префаба —
из компонента LODGroup (screenRelativeHeight каждого уровня: у травы WWT один уровень, ниже 2,9 % экрана её не видно).
Настройки, которые она уже поменяла сама (LodMode не Auto), не трогаются."""
from pathlib import Path
import re

from ..assets import model_import
from .unity_yaml import number

MOST = 4                                # столько порогов у нас в «Свойствах»


def from_fbx_meta(source):
    """Пороги из .meta модели FBX; [] — нет."""
    try:
        text = Path(f"{source}.meta").read_text(encoding="utf-8", errors="replace")
    except OSError:
        return []
    block = re.search(r"lODScreenPercentages:\s*\n((?:\s*-\s*[\d.eE+-]+\s*\n)+)", text)
    return [float(v) for v in re.findall(r"-\s*([\d.eE+-]+)", block.group(1))] if block else []


def from_lod_group(data):
    """Пороги из записи LODGroup."""
    lods = data.get("m_LODs") if isinstance(data, dict) else None
    return [number(lod.get("screenRelativeHeight")) for lod in lods or () if isinstance(lod, dict)]


def apply(model, edges):
    """Записать пороги в настройки модели. True — записаны."""
    edges = [e for e in edges[:MOST] if e > 0]
    if not edges or not Path(model).exists():
        return False
    settings = model_import.read_settings(model)
    if settings.get("LodMode", "Auto") != "Auto":
        return False
    settings["LodMode"] = "Screen"
    for k in range(MOST):
        settings[f"Lod{k}"] = round(edges[k] * 100, 4) if k < len(edges) else 0
    model_import.write_settings(model, settings)
    return True
