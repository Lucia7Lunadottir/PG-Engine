"""Звук: от файла до игры. Колонки молчат (PG_SILENT)."""
import json
import math
import struct
import wave

import pytest
from PyQt6.QtGui import QVector3D

from pg_editor.core import audio_mixer as mix, presets
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401


def make_wave(path, hz=440, seconds=2.0):
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as w:
        w.setparams((1, 2, 24000, 0, "NONE", ""))
        w.writeframes(b"".join(struct.pack("<h", int(math.sin(i * math.tau * hz / 24000) * 16000)) for i in range(int(24000 * seconds))))
    return path


# --- микшер --------------------------------------------------------------------------------
def test_mixer_is_saved_undone_and_read_back(game, tmp_path):    # noqa: F811
    win = game
    assert mix.names(win.doc.data["mixer"]) == ["Master", "Music", "Effects", "Voice", "UI"]
    strip = win.mixer.strips["Music"]
    strip.fader.setValue(500)
    strip.turn("reverb", True)
    assert win.doc.data["mixer"]["Music"]["volume"] == .5 and win.doc.data["mixer"]["Music"]["reverb"] == .4
    win.doc.undo.undo()
    assert win.doc.data["mixer"]["Music"]["reverb"] == 0 and ("reverb", "reverb") not in strip.knobs
    name = mix.add(win.doc, "Music")
    assert name == "Music 2" and name in win.mixer.strips
    win.workspace.saving.emit()
    assert mix.load(win.workspace.project) == {n: {**g, "order": i} for i, (n, g) in enumerate(sorted(win.doc.data["mixer"].items(), key=lambda p: p[1]["order"]))}
    win.doc.reset()                                              # открыли другую сцену
    assert win.doc.data["mixer"]["Music"]["volume"] == .5


def test_removed_group_gives_children_to_parent(win):
    mix.add(win.doc, "Magic")
    mix.change(win.doc, "Magic", {"parent": "Voice", "duck_by": "Voice"})
    mix.remove(win.doc, "Voice")
    assert win.doc.data["mixer"]["Magic"]["parent"] == "Master" and win.doc.data["mixer"]["Music"]["duck_by"] == ""
    mix.remove(win.doc, "Master")
    assert "Master" in win.doc.data["mixer"]


@pytest.mark.parametrize("text", ["", "[]", "{}", '[{"name":"A","parent":"B"},{"name":"B","parent":"A"}]', '[{"name":"Master","volume":"громко"},{"name":"A","parent":"A"},{"name":"B","parent":"нет"}]'])
def test_broken_mixer_file_is_fine(tmp_path, text):
    (tmp_path / mix.FILE).write_text(text)
    groups = mix.load(tmp_path)
    assert groups["Master"]["volume"] == 1 and all(g["parent"] in ("", "Master") for g in groups.values())


def test_every_effect_turns_on_and_off(win):
    strip = win.mixer.strips["Effects"]
    for effect in mix.EFFECTS:
        strip.turn(effect, True)
        assert mix.is_on(strip.group, effect) and any(e == effect for e, _f in strip.knobs)
        for (e, _f), knob in list(strip.knobs.items()):
            if e == effect:
                knob.setValue(900)
    strip.build_menu()
    win.mixer.grab()
    for effect in mix.EFFECTS:
        strip.turn(effect, False)
        assert not mix.is_on(strip.group, effect)


# --- редактор --------------------------------------------------------------------------------
def test_sound_dropped_on_scene_becomes_object(game, tmp_path):  # noqa: F811
    path = make_wave(tmp_path / "Audio/fire.wav", seconds=.1)
    game.assets.drop(str(path), QVector3D(1, 2, 3), None)
    item = game.doc.data["scene"][game.doc.selection["scene"][0]]
    assert item["name"] == "fire" and item["components"]["AudioSource"]["Clip"] == "Audio/fire.wav" and item["components"]["Transform"]["Position"] == [1, 2, 3]
    game.viewport.grab()                                         # круги слышимости рисуются
    group = next(e for p, e in game.inspector.editors if p[-1] == "Group")
    assert [group.box.itemText(i) for i in range(group.box.count())] == mix.names(game.doc.data["mixer"])


@built
def test_file_is_shown_and_listened(game, tmp_path):             # noqa: F811
    path = make_wave(tmp_path / "Audio/fire.wav", seconds=1.0)
    game.sound.show_file(str(path))
    view = game.sound.view
    wait(lambda: view.length)
    assert abs(view.length - 1) < .01 and max(view.wave.peaks) > .4
    view.toggle()
    wait(lambda: view.playing and view.wave.part > .1)
    view.toggle()
    wait(lambda: not view.playing)
    view.wave.sought.emit(.8)
    wait(lambda: view.wave.part > .8)
    wait(lambda: not view.playing)                               # доиграл сам
    game.doc.select("scene", [next(iter(game.doc.data["scene"]))])
    pause(50)
    game.sound.listen(str(path))                                 # волны на экране уже нет
    pause(200)


@built
def test_loop_marks_are_kept_in_passport(game, tmp_path):        # noqa: F811
    from pg_editor.core.assets import asset_meta
    from PyQt6.QtCore import QPointF
    from helpers import drag
    path = make_wave(tmp_path / "Audio/song.wav", seconds=4.0)
    game.sound.show_file(str(path))
    view = game.sound.view
    wait(lambda: view.length)
    assert view.wave.loop is None
    view.on.click()
    view.wave.resize(400, 110)
    drag(view.wave, QPointF(0, 50), QPointF(100, 50))            # начало петли — на первую секунду
    view.end.setValue(3.5)
    meta = asset_meta.read(path)
    assert abs(meta["loop_start"] - 1) < .05 and meta["loop_end"] == 3.5 and meta["guid"]
    view.seam.click()
    wait(lambda: view.wave.part > .7)
    wait(lambda: 0 < view.wave.part < .5, 15000)                 # перескочил на начало петли
    view.stop_wanted.emit()
    game.sound.show_file(str(path))                              # открыли снова — метки на месте
    wait(lambda: game.sound.view.length)
    assert game.sound.view.loop[1] == 3.5
    game.sound.view.on.click()
    assert asset_meta.read(path)["loop_end"] == 0


@built
def test_broken_file_is_told(game, tmp_path):                    # noqa: F811
    (tmp_path / "bad.mp3").write_text("нет")
    game.sound.show_file(str(tmp_path / "bad.mp3"))
    wait(lambda: game.sound.view.about.text())
    assert game.sound.view.length == 0


# --- игра --------------------------------------------------------------------------------------
@built
def test_sound_plays_in_game_and_mixer_hears_it(game, tmp_path): # noqa: F811
    win = game
    make_wave(tmp_path / "Audio/a.wav")
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/S6.cs").write_text('public partial struct S6 : IComponent { int n; void Update(ref AudioSource s) { if (++n == 60) { Audio.Play(new AudioClipLink("Audio/a.wav")); Console.WriteLine($"PLAY {s.IsPlaying} {s.Time > 0}"); } } }')
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    item = presets.create(win.doc, "music")
    win.doc.patch("x", "scene", item, ["components", "AudioSource", "Clip"], "Audio/a.wav")
    win.inspector.add_component("S6")
    win.docks["mixer"].show()
    win.docks["mixer"].raise_()
    win.show()
    play(win)
    level = lambda name: win.mixer.strips[name].meter.level      # noqa: E731
    wait(lambda: level("Music") > .1 and level("Master") > .1 and level("Voice") == 0, 15000)
    wait(lambda: any("PLAY True True" in x for _l, x in win.lines), 15000)
    wait(lambda: level("UI") > .1)                               # Audio.Play из кода
    win.mixer.strips["Music"].mute.click()                       # слышно сразу
    wait(lambda: level("Music") < .02, 8000)
    win.game_view.mute.setChecked(True)
    wait(lambda: level("Master") < .02, 8000)
    win.game_view.mute.setChecked(False)
    assert not errors(win), errors(win)


@built
def test_missing_sound_is_told(game):                            # noqa: F811
    item = presets.create(game.doc, "sound")
    game.doc.patch("x", "scene", item, ["components", "AudioSource", "Clip"], "Audio/нет.wav")
    play(game)
    wait(lambda: any("нет.wav" in e for e in errors(game)))


def test_old_scene_with_sound_opens(win):
    from pg_editor.core.sections import SECTIONS
    items = {"x": {"name": "a", "components": {"AudioSource": {"Clip": "a.wav", "Volume": .5, "Loop": True, "Spatial": False}}}}
    SECTIONS["scene"].repair(items)
    source = items["x"]["components"]["AudioSource"]
    assert source["Rolloff"] == "Smooth" and json.dumps(source) and source["Group"] == "Effects" and source["Volume"] == .5 and source["Loop"]
