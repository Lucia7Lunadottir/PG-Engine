"""Сборка игры: настройки, упаковка, окно, проверка готовой программы."""
import json
from pathlib import Path
import struct
import subprocess

import pytest

from helpers import run
from PyQt6.QtCore import Qt

from pg_editor.core import build_settings, presets
from pg_editor.engine import game_files
from pg_editor.engine.game_build import GameBuilder
from test_assets import png
from test_engine import built, wait
from test_play import errors, game, pause                               # noqa: F401

CACHE = Path.home() / ".cache/pg-engine-tests"                   # упаковать движок — 15 секунд: одного раза хватит


def test_settings_survive_nonsense(game, tmp_path):              # noqa: F811
    (tmp_path / build_settings.FILE).write_text('{"name": 5, "target": "dos", "scenes": ["no.pgscene", 7], "width": "x"}')
    values = build_settings.load(tmp_path)
    assert values["target"] == build_settings.LINUX and values["scenes"] == ["Scenes/Main.pgscene"] and values["width"] == 1920 and values["name"] == tmp_path.name
    profiles, active = build_settings.load_profiles(tmp_path)
    assert (len(profiles), active) == (1, 0)
    for junk in ('[]', '{"profiles": 5}', '{"profiles": [1, {"title": ""}, {"title": ""}], "active": []}', "junk"):
        (tmp_path / build_settings.FILE).write_text(junk)
        profiles, active = build_settings.load_profiles(tmp_path)
        assert len({profile["title"] for profile in profiles}) == len(profiles) >= 1 and active == 0


def test_old_build_file_becomes_a_profile(game, tmp_path):       # noqa: F811
    png(tmp_path / "logo.png", (1, 2, 3))
    (tmp_path / build_settings.FILE).write_text(json.dumps({"name": "Пони", "company": "Я", "version": "2.5", "icon": "logo.png", "target": build_settings.WINDOWS, "width": 1280, "height": 800, "fullscreen": False}))
    values = build_settings.load(tmp_path)
    assert (values["name"], values["company"], values["version"], values["icon"]) == ("Пони", "Я", "2.5", "logo.png")
    assert values["title"] == "Windows" and (values["width"], values["height"], values["fullscreen"]) == (1280, 800, False) and build_settings.place(values).name == "Пони Windows"


@pytest.mark.parametrize("text,words", [("DEMO;STEAM", ["DEMO", "STEAM"]), (" demo, 5x  A-B  X1 demo ", ["demo", "X1"]), ("", []), ("</x>;OK", ["OK"])])
def test_defines(text, words):
    assert build_settings.defines(text) == words


def test_only_what_game_needs_goes_in(tmp_path):
    for name in ("Scripts/A.cs", "Editor/B.cs", "Models/p.glb", "Models/p.blend", ".pg/x", "Data/t.csv", "Audio/s.wav.meta"):
        (tmp_path / name).parent.mkdir(exist_ok=True)
        (tmp_path / name).write_text("x")
    assert [file.relative_to(tmp_path).as_posix() for file in build_settings.files(tmp_path)] == ["Audio/s.wav.meta", "Data/t.csv", "Models/p.glb"]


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
    builder.build(tmp_path, {**build_settings.DEFAULTS, "name": "Игра", "folder": str(tmp_path)}, {})
    assert said == [("", "build.foreign")] and (place / "мои фото.txt").read_text() == "ценное"
    with pytest.raises(OSError):
        game_files.replace(tmp_path / "x", place)
    assert (place / "мои фото.txt").exists()


def edit(game, **values):
    """Поменять поля выбранного профиля — так, как просит окно «Сборка игры» (оно на C#)."""
    run(game, "build_edit", values=values)


def test_window_edits_profiles(game, tmp_path):                  # noqa: F811
    (tmp_path / "Scenes/Two.pgscene").write_text((tmp_path / "Scenes/Main.pgscene").read_text())
    link = game.builds.open()
    form = lambda: link.state()["form"]                           # noqa: E731
    edit(game, fullscreen=False, background=True, defines="STEAM, 5bad")
    edit(game, scenes=["Scenes/Main.pgscene", "Scenes/Two.pgscene", "Scenes/Нет такой.pgscene"])
    saved = build_settings.load(tmp_path)
    assert saved["defines"] == "STEAM" == form()["defines"] and not saved["fullscreen"] and saved["background"] and saved["scenes"] == ["Scenes/Main.pgscene", "Scenes/Two.pgscene"]
    assert [(scene["name"], scene["first"]) for scene in form()["scenes"]] == [("Scenes/Main.pgscene", True), ("Scenes/Two.pgscene", False)]
    run(game, "build_profile", do="add")                         # второй профиль: копия, дальше живёт сам по себе
    run(game, "build_profile", do="rename", index=1, title="Демо")
    edit(game, defines="DEMO")
    profiles, active = build_settings.load_profiles(tmp_path)
    assert active == 1 and [(profile["title"], profile["defines"]) for profile in profiles] == [("Linux", "STEAM"), ("Демо", "DEMO")] and build_settings.place(build_settings.load(tmp_path)).name.endswith(" Демо")
    run(game, "build_profile", do="choose", index=0)
    assert form()["defines"] == "STEAM" and build_settings.load(tmp_path)["defines"] == "STEAM"
    run(game, "build_profile", do="rename", index=0, title="Демо")       # одинаковые названия легли бы в одну папку
    assert [profile["title"] for profile in build_settings.load_profiles(tmp_path)[0]] == ["Демо 2", "Демо"]
    edit(game, scenes=[])
    progress = link.state()["progress"]
    assert not progress["can_build"] and not progress["can_run"]  # без сцен собирать нечего
    run(game, "build_profile", do="remove")
    run(game, "build_profile", do="remove")                      # последний не убрать
    assert [profile["title"] for profile in build_settings.load_profiles(tmp_path)[0]] == ["Демо"]
    with pytest.raises(ValueError):
        run(game, "build_profile", do="burn")


def test_graphics_api_and_shader_stripping(game, tmp_path):     # noqa: F811
    """Её просьбы 10.12: в профиле сборки — графические API (несколько, по порядку, «под лучший результат») и что делать
    с неиспользуемыми шейдерами."""
    from pg_editor.engine.game_build import GameBuilder
    link = game.builds.open()
    graphics = lambda: link.state()["form"]["graphics"]           # noqa: E731
    api = lambda name: next(item for item in graphics()["items"] if item["key"] == name)      # noqa: E731
    assert [item["key"] for item in graphics()["items"] if item["on"]] == ["Vulkan"] and graphics()["auto"]
    assert not api("Direct3D11")["enabled"] and "только Windows" in api("Direct3D11")["tip"]      # у Linux — только Vulkan
    edit(game, target=build_settings.WINDOWS)
    assert build_settings.load(tmp_path)["graphics"] == ["Direct3D11", "Direct3D12", "Vulkan"]        # автоматически — все, лучший первым
    edit(game, auto_graphics=False)
    edit(game, graphics=["Vulkan", "Direct3D11"], strip=False)                                  # сняла Direct3D 12, Vulkan — выше Direct3D 11
    saved = build_settings.load(tmp_path)
    assert (saved["graphics"], saved["auto_graphics"], saved["strip"]) == (["Vulkan", "Direct3D11"], False, False)
    assert "Vulkan → Direct3D11" in graphics()["order"]
    builder = GameBuilder()
    builder.values = saved
    assert builder.flavour == "win-x64" and builder.flavour_of("Direct3D11") == "win-x64-direct3d11"     # своя копия движка на API
    edit(game, target=build_settings.LINUX)
    assert build_settings.load(tmp_path)["graphics"] == ["Vulkan"]     # Direct3D на Linux не бывает


@built
def test_build_window_is_shown_and_edits_the_profile(game, tmp_path):     # noqa: F811
    """Окно «Сборка игры» — на C# (engine/src/PG.Editor/Building). Здесь — оно в редакторе: открывается отдельным окном,
    показывает профиль, галочка и кнопка системы меняют его, ход сборки виден. Списки с галочками — CheckListTests на C#."""
    import os
    link = game.builds.open()
    view = game.extensions.windows.views["builtin:build"]
    dialog = game.extensions.windows.dialogs["build"]
    texts = lambda: [draw["text"] for draw in view.picture.draws if draw.get("text")]       # noqa: E731

    def click(text):
        box = next(draw["box"] for draw in view.picture.draws if draw.get("text") == text)
        at = (box[0] + box[2] / 2, box[1] + box[3] / 2)
        for held in (False, True, False):
            view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": held})
    wait(lambda: {"Linux и Steam Deck", "Windows", "Собрать", "Собрать и запустить", "Scripting Defines"} <= set(texts()), 30000)
    assert any("Scenes/Main.pgscene" in text and "начало игры" in text for text in texts())
    assert dialog.isVisible() and dialog.windowTitle() == "Сборка игры"
    pause(500)                                                   # окно только что открылось: форма достраивается
    click("Windows")
    wait(lambda: build_settings.load(tmp_path)["target"] == build_settings.WINDOWS, 20000)
    wait(lambda: "Direct3D11 → Direct3D12 → Vulkan" in " ".join(texts()), 20000)      # форма показала новый порядок API (подсказка переносится по строкам)
    click("Работать в фоне")
    wait(lambda: build_settings.load(tmp_path)["background"], 20000)
    link.show_step("files", .5)                                  # так сборка говорит, что она делает
    wait(lambda: "Складываю файлы игры…" in texts() and "50%" in texts() and "Остановить" in texts(), 20000)
    link.show_end("Готово")
    wait(lambda: "Готово" in texts() and "Остановить" not in texts(), 20000)
    if os.environ.get("PG_SHOT"):
        pause(400)
        dialog.grab().save(os.environ["PG_SHOT"])
    assert game.builds.open() is link and not errors(game), errors(game)      # открыть ещё раз — то же окно


def test_old_single_graphics_api_becomes_a_list(tmp_path):
    """Профиль прошлой версии хранил один API строкой: он становится списком из одного, выбранным руками."""
    (tmp_path / build_settings.FILE).write_text(json.dumps({"target": build_settings.WINDOWS, "graphics": "Direct3D12"}))
    (profile,), _active = build_settings.load_profiles(tmp_path)
    assert (profile["graphics"], profile["auto_graphics"]) == (["Direct3D12"], False)


def test_graphics_bundle_puts_what_differs_into_folders(tmp_path):
    """Две копии движка под разные API: общее — в корне, разное — в graphics/<API>/, из описания программы оно убрано."""
    from pg_editor.engine import graphics_bundle
    for api, graphics in (("Direct3D11", b"d3d"), ("Vulkan", b"vk")):
        folder = tmp_path / api
        (folder / "data/db").mkdir(parents=True)
        (folder / "Stride.Graphics.dll").write_bytes(graphics)
        (folder / "PG.EditorHost.dll").write_bytes(graphics)              # главная — только своими номерами, берётся первая
        (folder / "data/db/default.bundle").write_bytes(graphics)          # ресурсы — одинаковые по сути, берутся первые
        (folder / "Same.dll").write_bytes(b"same")
        (folder / "PG.EditorHost.deps.json").write_text(json.dumps({"targets": {"x": {"Stride.Graphics/4.4": {"runtime": {"lib/Stride.Graphics.dll": {}}}}}}))
    (tmp_path / "Vulkan/Vortice.Vulkan.dll").write_bytes(b"vk")
    out = tmp_path / "out"
    moved = graphics_bundle.compose({"Direct3D11": tmp_path / "Direct3D11", "Vulkan": tmp_path / "Vulkan"}, out, "PG.EditorHost.dll")
    assert moved == {"Stride.Graphics.dll", "Vortice.Vulkan.dll"}
    assert (out / "graphics/order.txt").read_text().split() == ["Direct3D11", "Vulkan"]
    assert (out / "graphics/Vulkan/Stride.Graphics.dll").read_bytes() == b"vk" and (out / "graphics/Vulkan/Vortice.Vulkan.dll").exists()
    assert not (out / "Stride.Graphics.dll").exists() and (out / "Same.dll").exists() and (out / "PG.EditorHost.dll").read_bytes() == b"d3d"
    assert "Stride.Graphics.dll" not in (out / "PG.EditorHost.deps.json").read_text()


def test_graphics_bundle_keeps_files_only_one_api_has_in_their_folder(tmp_path):
    """Её сборка 10.12: у Direct3D 12 есть D3D12/D3D12Core.dll, у других API этой папки нет — сборка не должна падать."""
    from pg_editor.engine import graphics_bundle
    for api in ("Direct3D11", "Direct3D12"):
        (tmp_path / api).mkdir()
        (tmp_path / api / "Stride.Graphics.dll").write_bytes(api.encode())
    (tmp_path / "Direct3D12/D3D12").mkdir()
    (tmp_path / "Direct3D12/D3D12/D3D12Core.dll").write_bytes(b"core")
    out = tmp_path / "out"
    graphics_bundle.compose({"Direct3D11": tmp_path / "Direct3D11", "Direct3D12": tmp_path / "Direct3D12"}, out, "PG.EditorHost.dll")
    assert (out / "D3D12/D3D12Core.dll").read_bytes() == b"core" and (out / "graphics/Direct3D12/Stride.Graphics.dll").exists()


def test_game_is_named_in_settings(game, tmp_path):              # noqa: F811
    link = game.builds.open()
    run(game, "build_show", what="game")                         # кнопка «Название, значок, версия…»
    page = game.settings_window.link                             # окно «Настройки» — на C#; здесь его связка
    assert page.page == "Game" and "settings" in game.extensions.windows.dialogs
    run(game, "settings_set", name="Name", value="Пони")
    run(game, "settings_set", name="Version", value="3.1")
    about = link.state()["form"]["about"]
    assert "Пони" in about and "3.1" in about
    png(tmp_path / "Textures/значок.png", (1, 2, 3))
    run(game, "settings_set", name="Icon", value="Textures/значок.png")
    saved = build_settings.load(tmp_path)
    assert (saved["name"], saved["version"], saved["icon"]) == ("Пони", "3.1", "Textures/значок.png")


@built
def test_defines_of_the_profile_work_in_the_editor(game, tmp_path):      # noqa: F811
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/A.cs").write_text("""
#if DEMO
public partial struct OnlyDemo : IComponent { public float X; }
#endif
#if PG_EDITOR
public partial struct OnlyEditor : IComponent { public float X; }
#endif
""")
    from pg_editor.core import schema

    def compiled():
        game.play.build()
        wait(lambda: not game.play.building, 60000)
        assert not errors(game), errors(game)
        return {component_name for component_name in ("OnlyDemo", "OnlyEditor") if component_name in schema.COMPONENTS}
    assert compiled() == {"OnlyEditor"}
    game.builds.open()
    edit(game, defines="DEMO")
    assert compiled() == {"OnlyDemo", "OnlyEditor"}              # сам скрипт не меняли, а собрался заново
    done = []
    game.builds.scripts.built.disconnect()                       # готовая игра: без PG_EDITOR
    game.builds.scripts.built.connect(lambda: done.append(1))
    game.builds.scripts.build(str(tmp_path), ["DEMO", "PG_LINUX"])
    wait(lambda: done, 60000)
    assert {component_name for component_name in ("OnlyDemo", "OnlyEditor") if component_name in schema.COMPONENTS} == {"OnlyDemo"}
    assert compiled() == {"OnlyDemo", "OnlyEditor"}


@built
def test_whole_game_is_built_checked_and_rebuilt(game, tmp_path, monkeypatch):   # noqa: F811
    """От кнопки до программы, которая работает без редактора: со скриптом и второй сценой."""
    started = []
    monkeypatch.setattr("pg_editor.app.build.QProcess.startDetached", lambda *arguments: started.append(arguments))
    game.builds.builder.cache = CACHE
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Hi.cs").write_text('public partial struct Hi : IComponent { int n; void Update(in Transform t) { if (++n == 3) Console.Error.WriteLine("ПРИВЕТ"); } }')
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    presets.create(game.doc, "cube")
    game.inspector.add_component("Hi")
    game.workspace.save()
    (tmp_path / "Scenes/Two.pgscene").write_text(json.dumps({"format": 1, "scene": {}}))
    game.settings_window.open("Game")
    run(game, "settings_set", name="Name", value="Моя игра")
    link, ended, counts = game.builds.open(), [], []
    game.builds.builder.finished.connect(lambda *arguments: ended.append(arguments))
    game.builds.builder.shaders.connect(counts.append)
    edit(game, folder=str(tmp_path / "out"), scenes=["Scenes/Main.pgscene", "Scenes/Two.pgscene"])
    for times in (1, 2):                                         # второй раз — поверх первой сборки
        counts.clear()
        game.builds.start(run=True)
        wait(lambda: len(ended) == times, 240000)
        assert ended[-1][1] == "" and not errors(game), (ended, errors(game))
        # её просьба 10.12: сколько шейдеров и вариантов прошло и осталось. «Всего» в первый раз — по кэшу редактора, потом — по прошлой сборке, точно
        last = counts[-1]
        assert last["exact"] == (times == 2) and last["done"] > 0 and last["passed"] > 0, counts
        if times == 2:
            assert (last["passed"], last["done"]) == (last["total"], last["variants"]), last
        assert link.state()["progress"]["shaders"]["done"] == last["done"] and not link.state()["progress"]["busy"]
    place = tmp_path / "out/Моя игра Linux"
    assert {path.name for path in place.iterdir()} == {"Data", "Engine", "Licenses.txt", "Моя игра"} and [path.name for path in (tmp_path / "out").iterdir()] == [place.name]
    assert not list(place.rglob("*.cs")) and any((place / "Data/Shaders").rglob("*.spv")) and len(started) == 2
    inside = {path.name for path in (place / "Data").iterdir()}
    assert inside == {"Game.pgpack", "Shaders"} and not (place / "Engine/Game.dll").exists()        # ни сцен, ни кода снаружи
    secret = (place / "Data/Game.pgpack").read_bytes()
    assert not any(word.encode() in secret for word in ("ПРИВЕТ", "Scenes/Main", "Transform", "MeshRenderer"))     # короткое слово в 64 МБ шифра встретится и случайно
    assert not [path for path in place.rglob("*") if any(word in path.name.lower() for word in ("stridevr", "openvr", "openxr"))]
    done = subprocess.run([place / "Моя игра", "--player", place / "Data", "--check"], capture_output=True, text=True, timeout=120, env={"PG_SILENT": "1", "HOME": str(tmp_path), "PATH": ""})
    assert done.returncode == 0 and "ПРИВЕТ" in done.stderr and "scene: Two" in done.stderr, done.stderr
    (place / "Data/Game.pgpack").write_bytes(secret[:40] + b"oops" + secret[44:-9] + b"123456789")
    broken = subprocess.run([place / "Моя игра", "--player", place / "Data", "--check"], capture_output=True, text=True, timeout=120)
    assert broken.returncode != 0                                # проверка не слепая


@pytest.mark.parametrize("target", build_settings.TARGETS)
def test_nothing_for_vr_goes_in(tmp_path, target):
    for name in ("libstridevr.so", "stridevr.dll", "openvr_api.dll", "openxr_loader.dll", "Silk.NET.OpenXR.dll", "PG.Game.dll", "Stride.Engine.dll", "PG.EditorHost.dll", "PG.EditorHost", "PG.EditorHost.exe", "x.pdb"):
        (tmp_path / name).write_text("x")
    packer = game_files.Packer(tmp_path, "", tmp_path, {**build_settings.DEFAULTS, "target": target}, {}, None, tmp_path, None)
    assert sorted(path.name for path in packer._engine()) == ["PG.EditorHost.dll", "PG.Game.dll", "Stride.Engine.dll"]


def test_windows_icon(tmp_path):
    from pg_editor.engine import windows_icon
    png(tmp_path / "a.png", (10, 200, 30))
    data = windows_icon.ico(tmp_path / "a.png")
    assert data[:6] == bytes((0, 0, 1, 0, 1, 0)) and data[22:26] == b"\x89PNG" and windows_icon.ico(__file__) is None
    assert [windows_icon.number(version) for version in ("1.2 бета", "", "v5", "3.4.5.6.7")] == ["1.2", "1.0", "1.0", "3.4.5.6"]


def test_key_is_written_into_library(tmp_path):
    (tmp_path / "lib").write_bytes(b"code" + game_files.LOCK + bytes(32) + b"more")
    key = bytes(range(32))
    game_files.lock(tmp_path / "lib", key)
    data = (tmp_path / "lib").read_bytes()
    assert len(data) == 72 and bytes(byte ^ game_files.LOCK[index] ^ (index * 73 + 19) % 256 for index, byte in enumerate(data[36:68])) == key and data[68:] == b"more"
    (tmp_path / "no").write_bytes(b"x" * 100)
    with pytest.raises(OSError):
        game_files.lock(tmp_path / "no", key)
