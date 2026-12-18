"""Положение объектов в мире. Чистая математика: функции получают словарь объектов сцены."""
from copy import deepcopy

from PyQt6.QtGui import QMatrix4x4, QQuaternion, QVector3D

from . import shapes

ZERO = QVector3D(0, 0, 0)


def vector(values):
    """Список [x, y, z] из записи → QVector3D (вектор Qt, как Vector3)."""
    return QVector3D(*map(float, values))


def numbers(source_vector):
    """QVector3D → список [x, y, z], округлённый до 5 знаков (так пишется в файл сцены)."""
    return [round(number, 5) for number in (source_vector.x(), source_vector.y(), source_vector.z())]


def euler(rotation):
    """Поворот (QQuaternion) → углы Эйлера [x, y, z] в градусах."""
    return numbers(rotation.toEulerAngles())


def _chain(scene, item_id):
    """Transform объекта и всех родителей, начиная с корня. Папки ничего не сдвигают."""
    chain = []
    while item_id in scene:
        if transform := scene[item_id]["components"].get("Transform"):
            chain.append(transform)
        item_id = scene[item_id]["parent"]
    return reversed(chain)


def world_matrix(scene, item_id):
    """Матрица объекта в мире: Transform всех родителей и его собственный (как localToWorldMatrix)."""
    matrix4x4 = QMatrix4x4()
    for transform in _chain(scene, item_id):
        matrix4x4.translate(vector(transform["Position"]))
        matrix4x4.rotate(QQuaternion.fromEulerAngles(vector(transform["Rotation"])))
        matrix4x4.scale(vector(transform["Scale"]))
    return matrix4x4


def world_rotation(scene, item_id):
    """Поворот объекта в мире: повороты всех родителей и его собственный."""
    rotation = QQuaternion()
    for transform in _chain(scene, item_id):
        rotation = rotation * QQuaternion.fromEulerAngles(vector(transform["Rotation"]))
    return rotation


def origin(scene, item_id):
    """Где объект в мире (его точка 0, 0, 0)."""
    return world_matrix(scene, item_id).map(ZERO)


def visible(scene, item_id):
    """Включён ли объект и все его родители (выключенного родителя не видно со всеми детьми)."""
    while item_id in scene:
        if not scene[item_id]["active"]:
            return False
        item_id = scene[item_id]["parent"]
    return True


def _with(item, **values):
    """Копия записи с новыми значениями Transform."""
    parts = item["components"]
    return {**item, "components": {**parts, "Transform": {**parts["Transform"], **values}}}


def moved(scene, item, shift):
    """Копия записи, сдвинутая в мире на shift. None, если у родителя масштаб 0."""
    if item["parent"] in scene:
        inverse, ok = world_matrix(scene, item["parent"]).inverted()
        if not ok:
            return None
        shift = inverse.mapVector(shift)
    x, y, z = item["components"]["Transform"]["Position"]
    return _with(item, Position=[round(x + shift.x(), 5), round(y + shift.y(), 5), round(z + shift.z(), 5)])


def rotated(scene, item, turn):
    """Копия записи, повёрнутая в мире на кватернион turn вокруг своей точки."""
    parent = world_rotation(scene, item["parent"])
    local = QQuaternion.fromEulerAngles(vector(item["components"]["Transform"]["Rotation"]))
    return _with(item, Rotation=euler((parent.conjugated() * turn * parent * local).normalized()))


def with_parent(scene, item_id, parent):
    """Копия записи с новым родителем; на экране объект остаётся на месте."""
    result = deepcopy(scene[item_id])
    old = world_matrix(scene, result["parent"])
    new = world_matrix(scene, parent)
    result["parent"] = parent
    inverse, ok = new.inverted()
    transform = result["components"].get("Transform")
    if transform is None or not ok or old == new:
        return result
    local = inverse * world_matrix(scene, item_id)
    transform["Position"] = numbers(local.map(ZERO))
    transform["Scale"] = numbers(QVector3D(*(local.column(index).toVector3D().length() for index in range(3))))
    rotation = (world_rotation(scene, parent).conjugated() * world_rotation(scene, item_id)).normalized()
    transform["Rotation"] = euler(rotation)
    return result


def half_height(scene, item_id):
    """Сколько от центра объекта до его низа."""
    return extent(scene, item_id, QVector3D(0, 1, 0))


def extent(scene, item_id, direction):
    """Сколько от точки объекта до его края в сторону, обратную direction (единичному)."""
    body = shapes.of(scene[item_id])
    if body is None:
        return 0.0
    (middle, size), matrix = body, world_matrix(scene, item_id)
    half = sum(abs(QVector3D.dotProduct(matrix.column(index).toVector3D(), direction)) * size[index] for index in range(3)) / 2
    return half - QVector3D.dotProduct(matrix.mapVector(middle), direction)
