"""Из чего выбирать в поле компонента: клипы проекта, кости модели, группы микшера.

Один источник и для старых «Свойств» (поля на Qt), и для новых (C#, команда пульта choices).
"""
from pathlib import Path

from . import audio_mixer
from .anim import clips
from .assets import glb, mesh_materials


def bones_near(scene, item_id, project):
    """Кости модели объекта, а если её нет — ближайшего родителя с моделью."""
    item = scene.get(item_id)
    while item:
        model = item["components"].get("MeshRenderer", {}).get("Model", "")
        if model and project:
            try:
                return glb.bones(Path(project) / model)
            except (OSError, ValueError):
                return []
        item = scene.get(item.get("parent"))
    return []


def bones_of_model(project, key):
    """Кости модели-файла (её настройки открыты в «Свойствах»)."""
    try:
        return glb.bones(Path(project) / key) if project and key else []
    except (OSError, ValueError):
        return []


def shapes_of(scene, item_id, project):
    """Формы (blend shapes) модели самого объекта."""
    item = scene.get(item_id) or {"components": {}}
    model = item["components"].get("MeshRenderer", {}).get("Model", "")
    if not model or not project:
        return []
    try:
        return glb.shapes(Path(project) / model)
    except (OSError, ValueError):
        return []


def choices(doc, project, item_id, kind):
    """[(значение, как показать)] для полей-списков; None — у этого вида поля своего списка нет."""
    if kind == "clip":
        return [("", "")] + [(clip, clips.title(clip)) for clip in (clips.in_project(project) if project else [])]
    if kind in ("bone", "bones"):
        depth = {}
        for bone, parent in bones_near(doc.data["scene"], item_id, project):      # родитель всегда раньше ребёнка
            depth[bone] = depth.get(parent, -1) + 1
        return [("", "")] + [(bone, "   " * level + bone) for bone, level in depth.items()]       # отступ — как дерево костей
    if kind == "materials":                                  # слоты модели: ключ («#номер»), материал самой модели в нём, подпись
        mesh = (doc.data["scene"].get(item_id) or {"components": {}})["components"].get("MeshRenderer", {})
        return [(slot.key, slot.base, slot.name) for slot in (mesh_materials.slots(doc, project, mesh) if mesh else [])]
    if kind == "shapes":
        return [(name, name) for name in shapes_of(doc.data["scene"], item_id, project)]
    if kind == "audio_group":
        return [(name, name) for name in audio_mixer.names(doc.data["mixer"])]
    return None
