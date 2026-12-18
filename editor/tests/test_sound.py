"""Звук: от файла до игры. Колонки молчат (PG_SILENT)."""
import json
import math
import struct
import wave

import pytest
from PyQt6.QtGui import QVector3D

from helpers import run, editors
from pg_editor.core import audio_mixer, presets
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401


def make_wave(path, hz=440, seconds=2.0):
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as file:
        file.setparams((1, 2, 24000, 0, "NONE", ""))
        file.writeframes(b"".join(struct.pack("<h", int(math.sin(index * math.tau * hz / 24000) * 16000)) for index in range(int(24000 * seconds))))
    return path


# --- микшер --------------------------------------------------------------------------------
def test_mixer_is_saved_undone_and_read_back(game, tmp_path):    # noqa: F811
    win = game
    assert audio_mixer.names(win.doc.data["mixer"]) == ["Master", "Music", "Effects", "Voice", "Environment", "UI"]
    shown = lambda name: next(group for group in win.mixer.state()["groups"] if group["name"] == name)      # noqa: E731
    run(win, "mixer_change", name="Music", values={"volume": .4}, merge="volume")
    run(win, "mixer_change", name="Music", values={"volume": .5}, merge="volume")       # ползунок тянут: одна отмена
    run(win, "mixer_effect", name="Music", effect="reverb", on=True)
    assert win.doc.data["mixer"]["Music"]["volume"] == .5 and win.doc.data["mixer"]["Music"]["reverb"] == .4
    assert [effect["name"] for effect in shown("Music")["effects"]] == ["reverb", "duck"]       # у «Музыки» с начала стоит «тише под голос»
    win.doc.undo.undo()
    assert win.doc.data["mixer"]["Music"]["reverb"] == 0 and [effect["name"] for effect in shown("Music")["effects"]] == ["duck"]
    win.doc.undo.undo()
    assert win.doc.data["mixer"]["Music"]["volume"] == 1.0                             # оба шага ползунка — одной отменой
    run(win, "mixer_change", name="Music", values={"volume": .5})
    name = run(win, "mixer_new", name="Music")
    assert name == "Music 2" and shown(name)["menu"][0] == {"effect": "lowpass", "title": "Глушить высокое (под водой)", "on": False}
    win.workspace.saving.emit()
    assert audio_mixer.load(win.workspace.project) == {n: {**g, "order": index} for index, (n, g) in enumerate(sorted(win.doc.data["mixer"].items(), key=lambda properties: properties[1]["order"]))}
    win.doc.reset()                                              # открыли другую сцену
    assert win.doc.data["mixer"]["Music"]["volume"] == .5


@built
def test_mixer_window_shows_groups_and_edits_them(game):        # noqa: F811
    """Окно «Микшер» — на C# (engine/src/PG.Editor/Mixer). Здесь — оно в редакторе: полоски групп, кнопка M, новая группа,
    уровень громкости. Ползунки, меню и шкалы проверяет MixerTests на C#."""
    import os
    win = game
    name = "builtin:mixer"
    wait(lambda: name in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[name]
    win.resize(1400, 900)
    win.show()
    win.docks["mixer"].show()
    win.docks["mixer"].raise_()
    texts = lambda: [draw["text"] for draw in view.picture.draws if draw.get("text")]      # noqa: E731
    wait(lambda: {"Master", "Music", "Effects", "Voice", "UI", "＋ Группа"} <= set(texts()), 30000)
    assert texts().count("+0.0 dB") == 6 and texts().count("S") == 5          # у главной группы кнопки «слушать только её» нет

    def click(box):
        at = (box[0] + box[2] / 2, box[1] + box[3] / 2)
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True})
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})
    music = next(draw["box"] for draw in view.picture.draws if draw.get("text") == "Music")
    mute = min((draw["box"] for draw in view.picture.draws if draw.get("text") == "M" and draw["box"][0] > music[0]), key=lambda box: box[0])
    click(mute)                                                               # M у «Музыки»
    wait(lambda: win.doc.data["mixer"]["Music"]["mute"] and not win.extensions.busy, 20000)      # окно закончило действие — правка записана
    win.doc.undo.undo()
    assert not win.doc.data["mixer"]["Music"]["mute"]
    click(next(draw["box"] for draw in view.picture.draws if draw.get("text") == "＋ Группа"))
    wait(lambda: view.keys.typing, 20000)                                     # под кнопкой — поле имени
    for letter in "Magic":
        view.said.emit({"type": "text", "text": letter})
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: "Magic" in win.doc.data["mixer"] and "Magic" in texts(), 20000)
    win.mixer._levels({"levels": {"Music": 1.0}})                             # так игра говорит, насколько громко сейчас
    pause(600)
    if os.environ.get("PG_SHOT"):
        win.docks["mixer"].grab().save(os.environ["PG_SHOT"])
    assert win.mixer.level("Music") == 1.0 and not errors(win), errors(win)


def test_removed_group_gives_children_to_parent(win):
    audio_mixer.add(win.doc, "Magic")
    audio_mixer.change(win.doc, "Magic", {"parent": "Voice", "duck_by": "Voice"})
    audio_mixer.remove(win.doc, "Voice")
    assert win.doc.data["mixer"]["Magic"]["parent"] == "Master" and win.doc.data["mixer"]["Music"]["duck_by"] == ""
    audio_mixer.remove(win.doc, "Master")
    assert "Master" in win.doc.data["mixer"]


@pytest.mark.parametrize("text", ["", "[]", "{}", '[{"name":"A","parent":"B"},{"name":"B","parent":"A"}]', '[{"name":"Master","volume":"громко"},{"name":"A","parent":"A"},{"name":"B","parent":"нет"}]'])
def test_broken_mixer_file_is_fine(tmp_path, text):
    (tmp_path / audio_mixer.FILE).write_text(text)
    groups = audio_mixer.load(tmp_path)
    assert groups["Master"]["volume"] == 1 and all(group["parent"] in ("", "Master") for group in groups.values())


def test_every_effect_turns_on_and_off(win):
    group = lambda: next(group for group in win.mixer.state()["groups"] if group["name"] == "Effects")      # noqa: E731
    for effect in audio_mixer.EFFECTS:
        run(win, "mixer_effect", name="Effects", effect=effect, on=True)
        shown = next(effect_name for effect_name in group()["effects"] if effect_name["name"] == effect)
        assert audio_mixer.is_on(win.doc.data["mixer"]["Effects"], effect) and shown["knobs"]
        for knob in shown["knobs"]:                                  # каждую ручку — почти до упора
            run(win, "mixer_change", name="Effects", values={knob["field"]: knob["low"] + (knob["high"] - knob["low"]) * .9}, merge=knob["field"])
    assert all(item["on"] for item in group()["menu"])
    for effect in audio_mixer.EFFECTS:
        run(win, "mixer_effect", name="Effects", effect=effect, on=False)
    assert group()["effects"] == []
    with pytest.raises(ValueError):
        run(win, "mixer_effect", name="Нет такой", effect="reverb", on=True)
        assert not audio_mixer.is_on(strip.group, effect)


# --- редактор --------------------------------------------------------------------------------
def test_sound_dropped_on_scene_becomes_object(game, tmp_path):  # noqa: F811
    path = make_wave(tmp_path / "Audio/fire.wav", seconds=.1)
    game.assets.drop(str(path), QVector3D(1, 2, 3), None)
    item = game.doc.data["scene"][game.doc.selection["scene"][0]]
    assert item["name"] == "fire" and item["components"]["AudioSource"]["Clip"] == "Audio/fire.wav" and item["components"]["Transform"]["Position"] == [1, 2, 3]
    game.viewport.grab()                                         # круги слышимости рисуются
    group = next(field_editor for path, field_editor in editors(game) if path[-1] == "Group")
    assert [group.box.itemText(index) for index in range(group.box.count())] == audio_mixer.names(game.doc.data["mixer"])


def looked(game, path):
    """Спросить длину и картинку звука, как окно «Свойства» (SoundPage на C#), и дождаться ответа."""
    answers = []
    game.sound.link.looked.connect(answers.append)
    run(game, "sound_look", path=str(path))
    wait(lambda: answers, 20000)
    return answers[-1]


@built
def test_file_is_shown_and_listened(game, tmp_path):             # noqa: F811
    path = make_wave(tmp_path / "Audio/fire.wav", seconds=1.0)
    game.sound.show_file(str(path))
    assert run(game, "inspected") == {"kind": "sound", "path": str(path), "loop": [0.0, 0.0]}      # «Свойства» показывают звук
    answer = looked(game, path)
    assert abs(answer["length"] - 1) < .01 and max(answer["peaks"]) > .4
    at = []
    game.sound.link.at.connect(at.append)
    run(game, "sound_play", path=str(path))
    wait(lambda: any(seconds > .1 for seconds in at), 20000)
    run(game, "sound_stop")
    wait(lambda: at[-1] < 0, 20000)                              # остановили
    run(game, "sound_play", path=str(path), start=.8)
    wait(lambda: any(seconds > .8 for seconds in at), 20000)
    wait(lambda: at[-1] < 0, 20000)                              # доиграл сам
    game.doc.select("scene", [next(iter(game.doc.data["scene"]))])
    pause(50)
    game.sound.listen(str(path))                                 # звук в «Свойствах» уже не показан
    pause(200)


@built
def test_loop_marks_are_kept_in_passport(game, tmp_path):        # noqa: F811
    from pg_editor.core.assets import asset_meta
    path = make_wave(tmp_path / "Audio/song.wav", seconds=4.0)
    game.sound.show_file(str(path))
    assert run(game, "inspected")["loop"] == [0.0, 0.0]
    run(game, "sound_loop", path=str(path), start=1.0, end=3.5)  # метки петли из окна
    meta = asset_meta.read(path)
    assert meta["loop_start"] == 1.0 and meta["loop_end"] == 3.5 and meta["guid"]
    at = []
    game.sound.link.at.connect(at.append)
    run(game, "sound_play", path=str(path), start=3.0, loop=[1.0, 3.5])       # «послушать стык»
    wait(lambda: any(seconds > 3.2 for seconds in at), 20000)
    wait(lambda: 0 < at[-1] < 2.5, 15000)                        # перескочил на начало петли
    run(game, "sound_stop")
    game.sound.show_file(str(path))                              # открыли снова — метки на месте
    assert run(game, "inspected")["loop"] == [1.0, 3.5]
    run(game, "sound_loop", path=str(path), start=0, end=0)
    assert asset_meta.read(path)["loop_end"] == 0


@built
def test_broken_file_is_told(game, tmp_path):                    # noqa: F811
    (tmp_path / "bad.mp3").write_text("нет")
    game.sound.show_file(str(tmp_path / "bad.mp3"))
    answer = looked(game, tmp_path / "bad.mp3")
    assert answer["length"] == 0                                 # длины нет: окно скажет, что файл не прочитать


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
    level = win.mixer.level
    wait(lambda: level("Music") > .1 and level("Master") > .1 and level("Voice") == 0, 15000)
    wait(lambda: any("PLAY True True" in x for _l, x in win.lines), 15000)
    wait(lambda: level("UI") > .1)                               # Audio.Play из кода
    run(win, "mixer_change", name="Music", values={"mute": True})        # кнопка M в окне: слышно сразу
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
    wait(lambda: any("нет.wav" in error for error in errors(game)))


def test_old_scene_with_sound_opens(win):
    from pg_editor.core.sections import SECTIONS
    items = {"x": {"name": "a", "components": {"AudioSource": {"Clip": "a.wav", "Volume": .5, "Loop": True, "Spatial": False}}}}
    SECTIONS["scene"].repair(items)
    source = items["x"]["components"]["AudioSource"]
    assert source["Rolloff"] == "Smooth" and json.dumps(source) and source["Group"] == "Effects" and source["Volume"] == .5 and source["Loop"]
