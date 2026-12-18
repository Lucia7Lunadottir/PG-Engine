"""Все устройства и их кнопки и оси для вкладки «Управление»: клавиатура, мышь, геймпад, джойстик, касания.
Список — engine/src/PG.Game/Inputs/InputControls.cs, сборка движка пишет его в data/generated/input_controls.json. Вид каждого — кнопка, ось (−1…1) или X и Y; по нему окно выбора подсказывает, что подходит действию."""
import json
from pathlib import Path

DATA = json.loads((Path(__file__).resolve().parents[2] / "data" / "generated" / "input_controls.json").read_text(encoding="utf-8"))
KINDS = {control: group["kind"] for device in DATA["devices"] for group in device["groups"] for control in group["controls"]}

# тип действия -> какие виды ему подходят, лучшие первыми
FITS = {"Button": ("button", "axis"), "Axis": ("axis", "button", "vector"), "Vector2": ("vector", "axis"),
        "Vector3": ("vector3", "vector"), "Quaternion": ("quaternion",), "Integer": ("integer", "axis", "button")}


def devices():
    return DATA["devices"]


def kind(path):
    return KINDS.get(path, "button")


def best(paths, action_type=None):
    """Из нажатого и сдвинутого разом выбрать одно: для стика — сам стик, а не его ось; для кнопки — кнопку."""
    order = FITS.get(action_type, ("button", "vector", "axis"))
    usable = [path for path in paths if kind(path) in order]
    return min(usable, key=lambda path: (order.index(kind(path)), len(path)), default=None)
