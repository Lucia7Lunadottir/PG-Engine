"""Складывает собранную игру: движок, файлы игры, настройки. Идёт в стороне от окна."""
import json
from pathlib import Path
import secrets
import shutil
import struct
import subprocess

from ..core import build_settings as settings, ffmpeg_bundle
from . import windows_icon

EXE, HOST = "PG.EditorHost", b"PG.EditorHost.dll"
ROOM = 1024                     # столько места под имя оставил сам .NET
USELESS = (".pdb", ".xml", ".dbg")
EXTRA = ("createdump", "libmscordbi.so", "libmscordaccore.so", "PG.Generators.dll")        # для отладки и для редактора
VR = ("stridevr", "openvr", "openxr")           # без её «да» в игру не едут: Steam по ним решил бы, что игра для шлема
EXTRA_LINUX = ("Silk.NET.Direct3D11.dll", "Silk.NET.Direct3D.Compilers.dll", "Silk.NET.DXGI.dll", "libstrideaudio.so")
LOCK = b"PG-ENGINE-GAME-LOCK-PLACE-000001"       # см. engine/native/pg_physics.c
KEY = 32
WINDOW = 2                      # «программа с окном»: иначе Windows покажет чёрную консоль


def launcher(source, windows):
    """Программа, которую запускает игрок: она лежит снаружи, а движок — в папке Engine."""
    data = bytearray(Path(source).read_bytes())
    at = data.find(HOST + b"\0")
    name = (b"Engine\\" if windows else b"Engine/") + HOST
    if at < 0 or any(data[at + len(HOST):at + ROOM]):
        raise OSError("unknown launcher")
    data[at:at + len(name)] = name
    if windows:
        header = struct.unpack_from("<I", data, 0x3C)[0]
        struct.pack_into("<H", data, header + 24 + 68, WINDOW)
    return bytes(data)


def lock(library, key):
    """Вписать ключ игры в готовую библиотеку: в файлах игры его нет."""
    data = bytearray(Path(library).read_bytes())
    at = data.find(LOCK)
    if at < 0:
        raise OSError("no place for the key")
    data[at + KEY:at + 2 * KEY] = bytes(k ^ LOCK[i] ^ (i * 73 + 19) % 256 for i, k in enumerate(key))
    Path(library).write_bytes(data)


def new_key():
    """Нулевой байт в библиотеке означал бы «ключа нет» — но только если нулевые все."""
    return secrets.token_bytes(KEY)


class Packer:
    """Одна сборка: что и куда класть."""

    def __init__(self, player, host, project, values, start, code, out, tell):
        """player — упакованный движок; host — движок редактора, он умеет шифровать; out — пустая папка; tell(доля) — сколько готово."""
        self.player, self.host, self.project, self.values, self.start, self.out, self.tell = Path(player), Path(host), Path(project), values, start, Path(out), tell
        self.code = Path(code) if code and Path(code).exists() else None
        self.icon = self.project / values["icon"] if values["icon"] and (self.project / values["icon"]).is_file() else None
        self.windows = values["target"] == settings.WINDOWS

    def run(self):
        (self.out / "Data").mkdir(parents=True, exist_ok=True)
        self._copy(((p, self.out / "Engine" / p.relative_to(self.player)) for p in self._engine()), 0.0, .6)
        self.ffmpeg = self._ffmpeg()
        game = [(f"Assets/{p.relative_to(self.project).as_posix()}", p) for p in settings.files(self.project)]
        about = self.out / "Data/Game.json"
        about.write_text(json.dumps(self._about(), ensure_ascii=False), encoding="utf-8")
        if self.values["protect"]:
            self._hide(game, about)
        else:
            self._open(game)
        self.tell(1.0)
        return self._launcher()

    def _ffmpeg(self):
        """ffmpeg для видео — из профиля сборки (core/ffmpeg_bundle.py). Нельзя распространять — ValueError, сборка встанет."""
        if not self.values.get("ffmpeg"):
            return None
        verdict = ffmpeg_bundle.check(self.values["ffmpeg"], self.values["target"])
        if not verdict.ok:
            raise ValueError(verdict.problem)
        ffmpeg_bundle.put(self.values["ffmpeg"], self.out / "Engine", self.values["target"])
        return verdict

    def _engine(self):
        unwanted = EXTRA if self.windows else EXTRA + EXTRA_LINUX
        for p in sorted(self.player.rglob("*")):
            if p.is_file() and not p.name.endswith((*USELESS, ".exe")) and p.name not in (EXE, *unwanted) and not any(word in p.name.lower() for word in VR):
                yield p

    def _copy(self, pairs, low, high):
        pairs = list(pairs)
        for n, (source, target) in enumerate(pairs):
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, target)
            self.tell(low + (high - low) * (n + 1) / len(pairs))

    def _about(self):
        keys = ("name", "company", "version", "width", "height", "fullscreen", "vsync", "background")
        return {**{k: self.values[k] for k in keys}, "scenes": [settings.scene_name(s) for s in self.values["scenes"]], "start": self.start}

    def _open(self, game):
        """Без защиты: файлы как есть."""
        (self.out / "Data/Assets").mkdir(exist_ok=True)
        self._copy(((p, self.out / "Data" / name) for name, p in game), .6, .95)
        for source, target in ((self.code, "Engine/Game.dll"), (self.icon, "Data/Icon.png")):
            if source:
                shutil.copy2(source, self.out / target)

    def _hide(self, game, about):
        """Всё в один зашифрованный файл. Ключ у каждой сборки свой."""
        key, extra = new_key(), [("Game.json", about), *([("Game.dll", self.code)] if self.code else []), *([("Icon.png", self.icon)] if self.icon else [])]
        order = {"key": key.hex(), "out": str(self.out / "Data/Game.pgpack"), "files": [[name, str(p)] for name, p in (*extra, *game)]}
        done = subprocess.run(["dotnet", str(self.host), "--pack"], input=json.dumps(order) + "\n", text=True, capture_output=True)
        if done.returncode != 0:
            raise OSError(done.stderr.strip()[-600:] or "pack failed")
        about.unlink()
        lock(self.out / "Engine" / ("pgphysics.dll" if self.windows else "libpgphysics.so"), key)

    def _launcher(self):
        exe = self.out / (settings.safe_name(self.values["name"]) + (".exe" if self.windows else ""))
        made = windows_icon.launcher(self.values, self.icon, self.out.with_name(self.out.name + ".exe")) if self.windows else None
        exe.write_bytes(launcher(made or self.player / (EXE + (".exe" if self.windows else "")), self.windows))
        exe.chmod(0o755)
        if made:
            shutil.rmtree(self.out.with_name(self.out.name + ".exe"), ignore_errors=True)
        return exe


def licenses(source, out, ffmpeg=None):
    """Чужие библиотеки: их авторы просят называть себя. ffmpeg — Verdict, если его положили в игру."""
    extra = [ffmpeg_bundle.license_text(ffmpeg)] if ffmpeg else []
    lines = extra + [f"{name}\n  {v.get('license', '')}. {v.get('copyright') or v.get('authors', '')}\n  {v.get('url', '')}\n" for name, v in json.loads(Path(source).read_text(encoding="utf-8")).items()]
    (Path(out) / "Licenses.txt").write_text("\n".join(lines), encoding="utf-8")


def replace(ready, place):
    """Готовая сборка встаёт на место прошлой. Чужую папку не трогаем."""
    place = Path(place)
    if not settings.is_ours(place):
        raise OSError(str(place))
    place.parent.mkdir(parents=True, exist_ok=True)
    old = place.with_name(f".{place.name}.previous")
    if old.exists():
        shutil.rmtree(old)
    if place.exists():
        place.rename(old)
    Path(ready).rename(place)
    shutil.rmtree(old, ignore_errors=True)
