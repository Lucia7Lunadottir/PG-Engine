"""Сборка игры: настройки, упаковка, окно, проверка готовой программы."""
import json
from pathlib import Path
import struct
import subprocess

import pytest

from pg_editor.core import build_settings as settings, presets
from pg_editor.engine import game_files
from pg_editor.engine.game_build import GameBuilder
from test_engine import built, wait
from test_play import errors, game                               # noqa: F401

CACHE = Path.home() / ".cache/pg-engine-tests"                   # упаковать движок — 15 секунд: одного раза хватит


def test_settings_survive_nonsense(game, tmp_path):              # noqa: F811
    (tmp_path / settings.FILE).write_text('{"name": 5, "target": "dos", "scenes": ["no.pgscene", 7], "width": "x"}')
    values = settings.load(tmp_path)
    assert values["target"] == settings.LINUX and values["scenes"] == ["Scenes/Main.pgscene"] and values["width"] == 1920 and values["name"] == tmp_path.name
    settings.save(tmp_path, {**values, "name": "Моя игра"})
    assert settings.load(tmp_path)["name"] == "Моя игра"


def test_only_what_game_needs_goes_in(tmp_path):
    for name in ("Scripts/A.cs", "Editor/B.cs", "Models/p.glb", "Models/p.blend", ".pg/x", "Data/t.csv", "Audio/s.wav.meta"):
        (tmp_path / name).parent.mkdir(exist_ok=True)
        (tmp_path / name).write_text("x")
    assert [p.relative_to(tmp_path).as_posix() for p in settings.files(tmp_path)] == ["Audio/s.wav.meta", "Data/t.csv", "Models/p.glb"]


@pytest.mark.parametrize("windows", [False, True])
def test_launcher_points_into_engine_folder(tmp_path, windows):
    header = bytearray(4096)
    struct.pack_into("<I", header, 0x3C, 128)
    header[1000:1000 + len(game_files.HOST)] = game_files.HOST
    (tmp_path / "x").write_bytes(header)
    data = game_files.launcher(tmp_path / "x", windows)
    assert len(data) == 4096 and data[1000:].startswith((b"Engine\\" if windows else b"Engine/") + game_files.HOST + b"\0")
    assert struct.unpack_from("<H", data, 128 + 92)[0] == (2 if windows else 0)
    (tmp_path / "y").write_bytes(b"no")
    with pytest.raises(OSError):
        game_files.launcher(tmp_path / "y", windows)


def test_foreign_folder_is_never_replaced(tmp_path):
    place = tmp_path / "Игра Linux"
    place.mkdir()
    (place / "мои фото.txt").write_text("ценное")
    builder, said = GameBuilder(cache=tmp_path), []
    builder.finished.connect(lambda folder, error: said.append((folder, error)))
    builder.build(tmp_path, {**settings.DEFAULTS, "name": "Игра", "folder": str(tmp_path)}, {})
    assert said == [("", "build.foreign")] and (place / "мои фото.txt").read_text() == "ценное"
    with pytest.raises(OSError):
        game_files.replace(tmp_path / "x", place)
    assert (place / "мои фото.txt").exists()


def test_window_edits_settings(game, tmp_path):                  # noqa: F811
    (tmp_path / "Scenes/Two.pgscene").write_text((tmp_path / "Scenes/Main.pgscene").read_text())
    window = game.builds.open()
    window.name.setText("Пони")
    window.name.editingFinished.emit()
    window.full.click()
    window.scenes.item(1).setCheckState(window.scenes.item(0).checkState())
    saved = settings.load(tmp_path)
    assert saved["name"] == "Пони" and not saved["fullscreen"] and saved["scenes"] == ["Scenes/Main.pgscene", "Scenes/Two.pgscene"]
    for i in range(2):
        window.scenes.item(i).setCheckState(type(window.scenes.item(i).checkState()).Unchecked)
    assert not window.run.isEnabled()                            # без сцен собирать нечего
    window.close()


@built
def test_whole_game_is_built_checked_and_rebuilt(game, tmp_path, monkeypatch):   # noqa: F811
    """От кнопки до программы, которая работает без редактора: со скриптом и второй сценой."""
    started = []
    monkeypatch.setattr("pg_editor.app.build.QProcess.startDetached", lambda *a: started.append(a))
    game.builds.builder.cache = CACHE
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Hi.cs").write_text('public partial struct Hi : IComponent { int n; void Update(in Transform t) { if (++n == 3) Console.Error.WriteLine("ПРИВЕТ"); } }')
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    presets.create(game.doc, "cube")
    game.inspector.add_component("Hi")
    game.workspace.save()
    (tmp_path / "Scenes/Two.pgscene").write_text(json.dumps({"format": 1, "scene": {}}))
    window, ended = game.builds.open(), []
    game.builds.builder.finished.connect(lambda *a: ended.append(a))
    window.name.setText("Моя игра")
    window.folder.setText(str(tmp_path / "out"))
    window.scenes.item(1).setCheckState(window.scenes.item(0).checkState())
    window._edited()
    for times in (1, 2):                                         # второй раз — поверх первой сборки
        game.builds.start(run=True)
        wait(lambda: len(ended) == times, 240000)
        assert ended[-1][1] == "" and not errors(game), (ended, errors(game))
    place = tmp_path / "out/Моя игра Linux"
    assert {p.name for p in place.iterdir()} == {"Data", "Engine", "Licenses.txt", "Моя игра"} and [p.name for p in (tmp_path / "out").iterdir()] == [place.name]
    assert not list(place.rglob("*.cs")) and any((place / "Data/Shaders").rglob("*.spv")) and len(started) == 2
    done = subprocess.run([place / "Моя игра", "--player", place / "Data", "--check"], capture_output=True, text=True, timeout=120, env={"PG_SILENT": "1", "HOME": str(tmp_path), "PATH": ""})
    assert done.returncode == 0 and "ПРИВЕТ" in done.stderr and "scene: Two" in done.stderr, done.stderr
    (place / "Data/Game.json").write_text(json.dumps({"name": "x", "scenes": [], "start": {"entities": 5}}))
    broken = subprocess.run([place / "Моя игра", "--player", place / "Data", "--check"], capture_output=True, text=True, timeout=120)
    assert broken.returncode != 0                                # проверка не слепая
