"""Поиск по сцене и файлам проекта.

Слова ищутся в имени и пути. «t:свет» или «t:Light» — только такого типа, «-слово» — без него, «in:Models» — из этой папки.
"""
from dataclasses import dataclass
from pathlib import Path

from .anim import clips

# ALL — искать сразу везде
SCENE = "scene"
ASSET = "asset"
COMMAND = "command"
ALL = "all"
# тип файла -> расширения
FILE_TYPES = {"model": ("glb", "gltf"), "material": ("pgmat",), "texture": ("png", "jpg", "jpeg", "bmp", "tga"), "clip": ("anim", "pganim"),
              "controller": ("pgcontroller", "controller"), "prefab": ("pgprefab",), "scene": ("pgscene",), "script": ("cs",),
              "audio": ("wav", "ogg", "mp3", "flac"), "data": ("pgdata",), "panel": ("pgpanel",), "shader": ("pgshader", "pgsl"), "vfx": ("pgvfx",), "logic": ("pglogic",),
              # у этих тоже паспорт с постоянным номером: переложили вне редактора — ссылки не теряются (её вопрос 10.12)
              "lighting": ("pglight",), "navigation": ("pgnav",), "source": ("fbx", "obj", "blend", "dae", "3ds"),
              "video": ("mp4", "webm", "mkv", "mov", "ogv"), "page": ("html", "css", "uxml", "uss"), "font": ("ttf", "otf"),
              "timeline": ("pgtimeline",)}
TYPE_OF = {suffix: kind for kind, suffixes in FILE_TYPES.items() for suffix in suffixes}


@dataclass(frozen=True)
class Found:
    where: str              # SCENE или ASSET
    key: str                # id объекта или путь в проекте
    name: str
    place: str              # где лежит: папки или родители
    types: tuple            # слова для t:


def scene_items(doc):
    scene = doc.data["scene"]
    for item_id, entity in doc.ordered("scene"):
        if entity["folder"]:
            continue
        chain = []
        parent = entity["parent"]
        while parent in scene and len(chain) < 50:
            chain.insert(0, scene[parent]["name"])
            parent = scene[parent]["parent"]
        kinds = ("prefab",) if "source" in entity else ()
        yield Found(SCENE, item_id, entity["name"], " / ".join(chain), (*entity["components"], *kinds))


def asset_items(project):
    """Файлы проекта; клипы внутри моделей — отдельными строками."""
    project = Path(project)
    for path in sorted(project.rglob("*")):
        inside = path.relative_to(project)
        kind = TYPE_OF.get(path.suffix[1:].lower())
        if kind is None or any(part.startswith(".") for part in inside.parts) or not path.is_file():
            continue
        yield Found(ASSET, inside.as_posix(), path.stem, inside.parent.as_posix().strip("."), (kind, path.suffix[1:].lower()))
        if kind == "model":
            for clip in clips.in_file(project, path):
                yield Found(ASSET, clip, clip.partition("#")[2], inside.as_posix(), ("clip",))


def rank(item, query):
    """Насколько подходит: меньше — лучше; None — не подходит."""
    name = item.name.casefold()
    text = f"{item.name} {item.place} {item.key if item.where == ASSET else ''}".casefold()
    score = 0
    for word in query.casefold().split():
        if word.startswith("t:"):
            if not any(type.casefold().startswith(word[2:]) for type in item.types):
                return None
        elif word.startswith("in:"):
            if word[3:] not in item.place.casefold():
                return None
        elif word.startswith("-") and len(word) > 1:
            if word[1:] in text:
                return None
        elif word not in text:
            return None
        else:
            score += 0 if name == word else 1 if name.startswith(word) else 2 if word in name else 5
    return score


def find(items, query):
    ranked = [(score, index, item) for index, item in enumerate(items) if (score := rank(item, query)) is not None]
    return [item for _score, _n, item in sorted(ranked, key=lambda ranked_item: ranked_item[:2])]
