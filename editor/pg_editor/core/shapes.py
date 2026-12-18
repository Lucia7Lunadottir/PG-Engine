"""Габариты форм и моделей: для щелчка, рамки выделения и опускания на землю."""
from PyQt6.QtGui import QVector3D

from . import schema

NONE = (1.0, 1.0, 1.0)
_models = {}                    # файл модели -> (середина, размер); сообщает движок


def learn_model(name, low, high):
    _models[name] = (QVector3D(*((low_value + high_value) / 2 for low_value, high_value in zip(low, high))), tuple(max(high_value - low_value, 1e-3) for low_value, high_value in zip(low, high)))


def box(mesh):
    """(середина, размер) для значений MeshRenderer."""
    if mesh.get("Model") in _models:
        return _models[mesh["Model"]]
    return QVector3D(), schema.MESHES.get(mesh["Mesh"], NONE)


def of(entity):
    """То же для объекта; None, если у него нет тела."""
    mesh = entity["components"].get("MeshRenderer")
    return None if mesh is None else box(mesh)
