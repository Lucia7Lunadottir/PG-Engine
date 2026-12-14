"""
Виды ассетов (её правило 14.12: ассеты — ссылками, не текстом). Сами виды — struct с IAssetLink в движке
(engine/src/PG.Game/Core/Assets: TimelineLink, SceneLink, AudioClipLink…); сборка движка пишет их список
в data/generated/assets.json — этот файл руками не правят.

Вид называется asset:Timeline. В «Логике» переменная типа Timeline — поле TimelineLink, её кружок — asset:Timeline;
у узла вход-ассет без провода — выбор файла, в код идёт new TimelineLink("…"). В событии — тоже выбор файла.
"""
import json
from pathlib import Path

CATALOG = Path(__file__).resolve().parents[1] / "data" / "generated" / "assets.json"
PREFIX = "asset:"


def _load():
    """{asset:Timeline: {link, files}}; файла нет (движок ещё не собирали) — пусто."""
    try:
        return json.loads(CATALOG.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}


KINDS = _load()


def is_asset(kind):
    """asset:Timeline — ассет."""
    return kind in KINDS


def names():
    """Имена для списка типов «Логики»: Timeline, Scene…"""
    return [kind.removeprefix(PREFIX) for kind in KINDS]


def by_name(name):
    """Timeline → asset:Timeline (или None — это не ассет)."""
    kind = PREFIX + str(name)
    return kind if kind in KINDS else None


def link(kind):
    """Ссылка C#: global::PG.TimelineLink."""
    return KINDS[kind]["link"]


def field(kind):
    """Поле узла или события для ассета: выбор файла этих расширений; в код — завёрнутым в ссылку."""
    return {"kind": "file", "default": "", "options": list(KINDS[kind]["files"]), "link": link(kind)}
