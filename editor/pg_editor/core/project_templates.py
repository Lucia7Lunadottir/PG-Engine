"""Шаблоны нового проекта в лаунчере (её 19.12: «2д платформер, 2д от третьего лица, 2д пустое, 2д карты; 3д пустое,
3д от третьего лица, 3д от первого лица» — и карты двумя шаблонами: просто карты и карты, связанные Edge).

Шаблон — список расставленных заготовок (presets.PRESETS) и связей между ними. Первая сцена проекта = все его объекты."""
from dataclasses import dataclass, field


@dataclass(frozen=True)
class Placed:
    """Заготовка на месте: где стоит, как повёрнута, как зовут, чем отличается от заготовки (values: {компонент: {поле: значение}})."""
    preset: str
    position: tuple = (0, 0, 0)
    rotation: tuple = (0, 0, 0)
    name: str = ""
    values: dict = field(default_factory=dict)


@dataclass(frozen=True)
class Linked:
    """Связь Edge от объекта номер source к объекту номер target (номера — места в шаблоне)."""
    source: int
    target: int
    values: dict = field(default_factory=dict)


@dataclass(frozen=True)
class Template:
    items: tuple
    links: tuple = ()

    def scene(self, doc, make):
        """Раздел scene первой сцены: {id: запись}. make(doc, preset) — запись заготовки (presets.make)."""
        from . import schema
        from .document import new_id
        scene, ids = {}, []
        for order, placed in enumerate(self.items):
            item = make(doc, placed.preset)
            item["order"] = order
            item["components"]["Transform"].update(Position=[float(value) for value in placed.position], Rotation=[float(value) for value in placed.rotation])
            if placed.name:
                item["name"] = placed.name
            for component, values in placed.values.items():          # своё поверх заготовки; нет такого компонента — добавить
                item["components"].setdefault(component, schema.defaults(schema.COMPONENTS[component])).update(values)
            ids.append(new_id())
            scene[ids[-1]] = item
        for order, link in enumerate(self.links, len(self.items)):
            item = make(doc, "edge")
            item["order"], item["name"] = order, f"{scene[ids[link.source]]['name']} → {scene[ids[link.target]]['name']}"
            item["components"]["Edge"].update(From=ids[link.source], To=ids[link.target], **link.values)
            scene[new_id()] = item
        return scene


CAMERA_3D = Placed("camera", (0, 3, 8), (-15, 0, 0))
LIGHT = Placed("light", (3, 6, 2), (-50, 30, 0))
SKY = Placed("sky")
GROUND_3D = Placed("plane", name="Ground", values={"MeshRenderer": {"Color": "#8a9a7b"}})
CAMERA_2D = Placed("camera_2d", (0, 0, 10))

CARD = {"SpriteRenderer": {"Color": "#f4efe6"}, "Collider2D": {}}
CARD_SIZE = (1.4, 2, 1)
TABLE = Placed("sprite", name="Table", values={"Transform": {"Scale": [18.0, 10.0, 1.0]}, "SpriteRenderer": {"Color": "#2f5d45", "SortingOrder": -10}})


def _card(name, position, rotation=0.0, order=0):
    values = {component: dict(fields) for component, fields in CARD.items()}
    values["Transform"] = {"Scale": [float(value) for value in CARD_SIZE]}
    values["SpriteRenderer"]["SortingOrder"] = order
    return Placed("sprite", position, (0, 0, rotation), name, values)


def _wall(position, scale):
    return Placed("ground_2d", position, name="Wall", values={"Transform": {"Scale": [float(value) for value in scale]}})


HAND = tuple(_card(f"Card {index + 1}", (-3.2 + index * 1.6, -2.6 - abs(index - 2) * .12, 0), (2 - index) * 4.0, index) for index in range(5))
DECK = tuple(_card("Deck" if index == 2 else f"Deck {index + 1}", (-6 + index * .06, 2 - index * .06, 0), 0.0, index) for index in range(3))
BOARD = (("Start", (-6, 0)), ("Forest", (-2, 2.5)), ("River", (-2, -2.5)), ("Castle", (2, 2.5)), ("Cave", (2, -2.5)), ("Finish", (6, 0)))
ROAD = {"Arrow": True, "Gap": 110.0, "Width": 6.0, "Color": "#e6d6a8"}

TEMPLATES = {
    "3d_third_person": Template((CAMERA_3D, LIGHT, SKY, GROUND_3D, Placed("hero3", (0, 0.5, 0)))),
    "3d_first_person": Template((CAMERA_3D, LIGHT, SKY, GROUND_3D, Placed("hero1", (0, 0.5, 0)),
                                 Placed("cube", (3, 0.5, -4)), Placed("cube", (-4, 0.5, -6)))),
    "3d_empty": Template((CAMERA_3D, LIGHT, SKY)),
    "3d": Template((CAMERA_3D, LIGHT, SKY, GROUND_3D, Placed("pony", (0, 0.5, 0)))),      # прежний «3D»: пони без управления; в лаунчере его нет
    "2d_platformer": Template((CAMERA_2D, SKY, Placed("ground_2d", (0, -3, 0)), Placed("box_2d", (3, 1, 0)),
                               Placed("hero_2d", (0, -1, 0)), Placed("follow_camera_2d", (0, 0, 10)))),
    "2d_top_down": Template((CAMERA_2D, SKY, _wall((0, 5, 0), (17, 1, 1)), _wall((0, -5, 0), (17, 1, 1)), _wall((-8, 0, 0), (1, 9, 1)),
                             _wall((8, 0, 0), (1, 9, 1)), Placed("hero_top_down"), Placed("enemy_top_down", (5, 2, 0)), Placed("follow_camera_2d", (0, 0, 10)))),
    "2d_empty": Template((CAMERA_2D, SKY)),
    "2d_cards": Template((CAMERA_2D, SKY, TABLE, *DECK, *HAND)),
    "2d_card_links": Template((CAMERA_2D, SKY, TABLE, *(_card(name, (x, y, 0)) for name, (x, y) in BOARD)),
                              tuple(Linked(3 + source, 3 + target, ROAD) for source, target in ((0, 1), (0, 2), (1, 3), (2, 4), (3, 5), (4, 5)))),
}
# прежние имена: проекты и вызовы до 19.12.2026
OLD_NAMES = {"2d": "2d_platformer", "empty": "3d_empty"}
# порядок карточек в лаунчере: шаблон, значок
LAUNCHER = (("3d_third_person", "▦"), ("3d_first_person", "◉"), ("3d_empty", "◻"), ("2d_platformer", "▭"),
            ("2d_top_down", "▣"), ("2d_empty", "□"), ("2d_cards", "▯"), ("2d_card_links", "⇄"))


def of(name):
    name = OLD_NAMES.get(name, name)
    return TEMPLATES[name] if name in TEMPLATES else TEMPLATES["3d"]
