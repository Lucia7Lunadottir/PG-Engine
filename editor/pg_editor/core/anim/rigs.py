"""Что движок нашёл в скелете модели сам: тип (пони, человек…) и цепочки костей (engine: RigMap, сообщение «model»).
Это видно в карточке Rig и в настройках модели — как сопоставление костей у Avatar: что нашлось само, чего не хватает."""
from PyQt6.QtCore import QObject, pyqtSignal


KINDS = ("Pony", "Humanoid", "Quadruped", "Bird", "Generic")
BODY = ("Spine", "Neck", "Head")
FOUR = ("LeftArm", "RightArm", "LeftLeg", "RightLeg")
NEEDS = {"Pony": (*BODY, "Tail", *FOUR), "Quadruped": (*BODY, "Tail", *FOUR), "Humanoid": (*BODY, *FOUR),
         "Bird": (*BODY, "LeftWing", "RightWing", "LeftLeg", "RightLeg"), "Generic": ()}      # как RigMap.Needs в движке


class _Known(QObject):
    learned = pyqtSignal(str)       # модель, про скелет которой стало известно


known = _Known()
_rigs = {}
ask = None                          # ask(модель) — попросить движок рассказать о скелете; ставит AssetActions


def learn(model, rig):
    if rig:
        _rigs[model] = rig
        known.learned.emit(model)


def of(model):
    """{kind, chains: {цепочка: [кости]}} или None — движок ещё не рассказал (тогда просим)."""
    if model not in _rigs and ask and model:
        ask(model)
    return _rigs.get(model)


def model_of(scene, item):
    """Модель объекта или первого из его детей (персонаж часто — пустой объект с моделью внутри)."""
    family = [item] + [entity_id for entity_id in scene if _inside(scene, entity_id, item)]
    return next((mesh for entity_id in family if (mesh := scene[entity_id]["components"].get("MeshRenderer", {}).get("Model"))), None)


def _inside(scene, key, root):
    while (key := scene.get(key, {}).get("parent")) is not None:
        if key == root:
            return True
    return False
