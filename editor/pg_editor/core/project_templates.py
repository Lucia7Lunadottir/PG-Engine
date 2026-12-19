"""Шаблоны нового проекта в лаунчере (её 19.12: «2д платформер, 2д от третьего лица, 2д пустое, 2д карты; 3д пустое,
3д от третьего лица, 3д от первого лица» — и карты двумя шаблонами: просто карты и карты, связанные Edge).

Шаблон — список расставленных заготовок (presets.PRESETS) и связей между ними. Первая сцена проекта = все его объекты."""
from dataclasses import dataclass, field
from pathlib import Path


@dataclass(frozen=True)
class Placed:
    """Заготовка на месте: где стоит, как повёрнута, как зовут, чем отличается от заготовки (values: {компонент: {поле: значение}})."""
    preset: str
    position: tuple = (0, 0, 0)
    rotation: tuple = (0, 0, 0)
    name: str = ""
    values: dict = field(default_factory=dict)


@dataclass(frozen=True)
class Ref:
    """Значение поля — объект шаблона номер index (его id появится при сборке сцены)."""
    index: int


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
    kit: object = None                  # что ещё положить в папку проекта: write(folder) — скрипты, картинки

    def write(self, folder):
        if self.kit:
            self.kit.write(folder)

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
            put(item, placed.values)
            ids.append(new_id())
            scene[ids[-1]] = item
        for item in scene.values():                                  # Ref(номер) → id того объекта
            for values in item["components"].values():
                values.update({key: ids[value.index] for key, value in values.items() if isinstance(value, Ref)})
        for order, link in enumerate(self.links, len(self.items)):
            item = make(doc, "edge")
            item["order"], item["name"] = order, f"{scene[ids[link.source]]['name']} → {scene[ids[link.target]]['name']}"
            item["components"]["Edge"].update(From=ids[link.source], To=ids[link.target], **link.values)
            scene[new_id()] = item
        return scene


def put(item, values):
    """Своё поверх заготовки ({компонент: {поле: значение}}); нет такого компонента — добавить."""
    from . import schema
    for component, fields in values.items():
        known = schema.COMPONENTS.get(component)             # компонента скрипта до сборки ещё нет: только свои поля
        item["components"].setdefault(component, schema.defaults(known) if known else {}).update(fields)


CAMERA_3D = Placed("camera", (0, 3, 8), (-15, 0, 0))
LIGHT = Placed("light", (3, 6, 2), (-50, 30, 0))
SKY = Placed("sky")
GROUND_3D = Placed("plane", name="Ground", values={"Transform": {"Scale": [4, 1, 4]}, "MeshRenderer": {"Color": "#8a9a7b"}})     # 40 × 40 м: есть где пройтись
CAMERA_2D = Placed("camera_2d", (0, 0, 10))

PLACES = (("Start", "flag", "#c8324a", (-6, 0)), ("Forest", "tree", "#4f8a3c", (-2, 2.4)), ("River", "waves", "#3a7fc0", (-2, -2.4)),
          ("Castle", "tower", "#7a5aa8", (2, 2.4)), ("Cave", "cave", "#8a6a4a", (2, -2.4)), ("Finish", "star", "#d4a12a", (6, 0)))
ROADS = ((0, 1), (0, 2), (1, 3), (2, 4), (3, 5), (4, 5))
HAND = (("A", "Hearts"), ("K", "Spades"), ("Q", "Diamonds"), ("J", "Clubs"), ("10", "Hearts"))
DECK = (("9", "Spades"), ("8", "Diamonds"), ("7", "Clubs"), ("6", "Hearts"), ("5", "Spades"), ("4", "Diamonds"))
# крафт: карта-итог → её части (Parts). Части без своих частей — просто карты. Имя = имя файла префаба = Kind
CRAFT = (("House", "house", "#b5523b", ("Window", "Door", "Walls", "Furniture")), ("Window", "window", "#3a7fc0", ()),
         ("Door", "door", "#8a5a32", ("Handle", "Lock")), ("Walls", "bricks", "#a8553a", ()), ("Furniture", "chair", "#6a7a3a", ()),
         ("Handle", "handle", "#7a7a86", ()), ("Lock", "padlock", "#9a7a2a", ()))
RECIPES = ("House", "Door")                               # что можно собрать стопкой
PLAY_ZONE = (-4.8, -1.2, 8.4, 4.5)                     # где на сукне светлая рамка «клади сюда» (метры)
ROAD = {"Arrow": True, "Gap": 110.0, "Width": 6.0, "Color": "#e6d6a8"}


class FileKit:
    """Готовые файлы шаблона: папка data/project_templates/<name> копируется в проект как есть (то, что уже есть, не трогает)."""

    FOLDER = Path(__file__).resolve().parent.parent / "data" / "project_templates"

    def __init__(self, name):
        self.source = self.FOLDER / name

    def write(self, folder):
        for source in sorted(self.source.rglob("*")):
            target = Path(folder) / source.relative_to(self.source)
            if source.is_file() and not target.exists():
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(source.read_bytes())


FACE_THE_LEVEL = (0, 180, 0)        # модель glTF смотрит на +Z (к камере сцены), уровень — на −Z
PONY = FileKit("pony")              # её пони Pony из «Peace in the Abyss» (19.12: «возьми пока что Pony») вместо капсулы
PONY_HERO = {"MeshRenderer": {"Model": "Models/Pony/Pony.glb"},
             "Animator": {"Controller": "Animations/V3/Pony.pgcontroller"},     # её анимации аликорна: шаг, бег, полёт, рывок…
             "SpringBone": {"Bones": "Tail, Tail.001, Tail.002, Tail.003, Tail.004, Tail.005, Tail.006, L Hair, L Hair.001, "
                                     "L Hair.002, L Hair.002_end, R Hair, R Hair.001, R Hair.002, R Hair.003, R Hair.003_end",
                            "Stiffness": 0.08, "Damping": 0.168}}      # хвост и грива качаются, как у неё в игре
# от третьего лица — ещё прыжок, рывок и полёт с её настройками из «Peace in the Abyss»
PONY_FLIGHT = {"JumpController": {"JumpPower": 5, "UltraJumpPower": 10, "UltraJumpDuration": 0.53},
               "DashController": {"DashSpeed": 7.5, "DashDuration": 0.75, "DashCooldown": 0.1},
               "FlyController": {"GlideSpeed": 15, "FlyingGravity": -4, "FlyUpForce": 20, "MaxDiveSpeed": 35, "GlideSink": 3.3},
               "MovementCameraFOV": {"RunFOV": 90}}


# меню «Создать» (её 19.12: «я создала объект пони, это всё ещё Capsule»): заготовка → (файлы, что поверх неё)
MODELS = {"pony": (PONY, PONY_HERO),
          "hero3": (PONY, {**PONY_HERO, **PONY_FLIGHT}),
          "hero1": (PONY, {**PONY_HERO, "FirstPersonMovement": {"LookHeight": .76}})}


def with_model(item, preset, folder):
    """Объект из меню — с настоящей моделью: файлы модели в проект (что уже есть — не трогает), поля поверх заготовки."""
    if preset not in MODELS or not folder:
        return item
    kit, values = MODELS[preset]
    kit.write(folder)
    put(item, values)
    return item


class CardKit:
    """Что шаблон карт кладёт в проект: скрипты C# (data/project_templates/cards) и картинки (core/card_art.py)."""

    SCRIPTS = Path(__file__).resolve().parent.parent / "data" / "project_templates" / "cards"

    def __init__(self, board):
        self.board = board

    def write(self, folder):
        from .card_art import CardArt
        scripts = Path(folder) / "Scripts" / "Cards"
        scripts.mkdir(parents=True, exist_ok=True)
        for source in sorted(self.SCRIPTS.glob("*.cs")):
            target = scripts / source.name
            if not target.exists():
                target.write_text(source.read_text(encoding="utf-8"), encoding="utf-8")
        art = CardArt(folder)
        art.table(None if self.board else PLAY_ZONE)
        if self.board:
            for name, emblem, color, _place in PLACES:
                art.place(name, emblem, color)
            art.token()
            return
        art.back()
        for rank, suit in (*HAND, *DECK):
            art.face(rank, suit)
        for name, emblem, color, parts in CRAFT:
            art.place(name, emblem, color)
            self._prefab(folder, name, parts)

    @staticmethod
    def _prefab(folder, name, parts):
        """Префаб карты-предмета: Prefabs/Cards/<имя>.pgprefab. Parts — префабы её частей."""
        import json
        from .document import Document, new_id
        from .presets import make
        record = make(Document(), "sprite")
        record["name"] = name
        record["components"]["SpriteRenderer"].update(Sprite=_picture(name), PixelsPerUnit=200.0, Color="#ffffff")
        record["components"]["Card"] = _item_card(name, parts)
        root = new_id()
        path = Path(folder) / _prefab_path(name)
        path.parent.mkdir(parents=True, exist_ok=True)
        if not path.exists():
            path.write_text(json.dumps({"format": 1, "root": root, "items": {root: record}}, ensure_ascii=False, indent=1), encoding="utf-8")


def _wall(position, scale):
    return Placed("ground_2d", position, name="Wall", values={"Transform": {"Scale": [float(value) for value in scale]}})


def _prefab_path(name):
    return f"Prefabs/Cards/{name}.pgprefab"


def _item_card(name, parts):
    return {"Face": _picture(name), "StartsIn": "Table", "Kind": name, "Parts": [{"Value": _prefab_path(part)} for part in parts]}


def _picture(name):
    return f"Textures/Cards/{name}.png"


def _card(name, face, position, starts_in):
    sprite = {"Sprite": _picture(face if starts_in != "Deck" else "Back"), "PixelsPerUnit": 200.0}
    card = {"Face": _picture(face), "Back": _picture("Back"), "StartsIn": starts_in}
    return Placed("sprite", position, name=name, values={"SpriteRenderer": sprite, "Card": card})


def _table(rules):
    return Placed("sprite", name="Table", values={"SpriteRenderer": {"Sprite": _picture("Table"), "PixelsPerUnit": 50.0, "SortingOrder": -100},
                                                  "CardTableRules": rules})


CARD_TABLE = (CAMERA_2D, SKY, _table({"Recipes": [{"Value": _prefab_path(name)} for name in RECIPES]}),
              Placed("sprite", (2.5, 1.6, 0), name="House", values={"SpriteRenderer": {"Sprite": _picture("House"), "PixelsPerUnit": 200.0},
                                                                    "Card": _item_card("House", CRAFT[0][3])}),
              *(_card(f"Deck {index + 1}", f"{suit} {rank}", (-6.2, 1.6, 0), "Deck") for index, (rank, suit) in enumerate(DECK)),
              *(_card(f"Card {index + 1}", f"{suit} {rank}", ((index - 2) * 1.3, -3.3, 0), "Hand") for index, (rank, suit) in enumerate(HAND)))
BOARD_START = 3                                         # номер первой карты-места в шаблоне
TOKEN = 3 + len(PLACES)
BOARD = (CAMERA_2D, SKY, _table({"Board": True, "Token": Ref(TOKEN), "TokenStart": Ref(BOARD_START)}),
         *(Placed("sprite", (x, y, 0), name=name, values={"SpriteRenderer": {"Sprite": _picture(name), "PixelsPerUnit": 200.0},
                                                          "Card": {"Face": _picture(name), "StartsIn": "Table"}}) for name, _emblem, _color, (x, y) in PLACES),
         Placed("sprite", (-6, .55, 0), name="Token", values={"SpriteRenderer": {"Sprite": _picture("Token"), "PixelsPerUnit": 200.0, "SortingOrder": 4000},
                                                              "BoardToken": {}}))


TEMPLATES = {
    "3d_third_person": Template((CAMERA_3D, LIGHT, SKY, GROUND_3D, Placed("hero3", rotation=FACE_THE_LEVEL, name="Pony", values={**PONY_HERO, **PONY_FLIGHT})), kit=PONY),
    "3d_first_person": Template((CAMERA_3D, LIGHT, SKY, GROUND_3D, Placed("hero1", rotation=FACE_THE_LEVEL, name="Pony", values={**PONY_HERO, "FirstPersonMovement": {"LookHeight": .76}}),
                                 Placed("cube", (1.5, 0.5, -8)), Placed("cube", (-3, 0.5, -12))), kit=PONY),
    "3d_empty": Template((CAMERA_3D, LIGHT, SKY)),
    "3d": Template((CAMERA_3D, LIGHT, SKY, GROUND_3D, Placed("pony", (0, 0.5, 0)))),      # прежний «3D»: пони без управления; в лаунчере его нет
    "2d_platformer": Template((CAMERA_2D, SKY, Placed("ground_2d", (0, -3, 0)), Placed("box_2d", (3, 1, 0)),
                               Placed("hero_2d", (0, -1, 0)), Placed("follow_camera_2d", (0, 0, 10)))),
    "2d_top_down": Template((CAMERA_2D, SKY, _wall((0, 5, 0), (17, 1, 1)), _wall((0, -5, 0), (17, 1, 1)), _wall((-8, 0, 0), (1, 9, 1)),
                             _wall((8, 0, 0), (1, 9, 1)), Placed("hero_top_down"), Placed("enemy_top_down", (5, 2, 0)), Placed("follow_camera_2d", (0, 0, 10)))),
    "2d_empty": Template((CAMERA_2D, SKY)),
    "2d_cards": Template(CARD_TABLE, kit=CardKit(board=False)),
    "2d_card_links": Template(BOARD, tuple(Linked(BOARD_START + source, BOARD_START + target, ROAD) for source, target in ROADS), kit=CardKit(board=True)),
}
# прежние имена: проекты и вызовы до 19.12.2026
OLD_NAMES = {"2d": "2d_platformer", "empty": "3d_empty"}
# порядок карточек в лаунчере: шаблон, значок
LAUNCHER = (("3d_third_person", "▦"), ("3d_first_person", "◉"), ("3d_empty", "◻"), ("2d_platformer", "▭"),
            ("2d_top_down", "▣"), ("2d_empty", "□"), ("2d_cards", "▯"), ("2d_card_links", "⇄"))


def of(name):
    name = OLD_NAMES.get(name, name)
    return TEMPLATES[name] if name in TEMPLATES else TEMPLATES["3d"]
