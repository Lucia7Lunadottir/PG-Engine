"""Timeline в редакторе без запуска игры: «Сцена» и Game — один мир.
Субтитры (это UI) видны в окне Game, частицы идут только во время своего клипа, звук Timeline звучит, пока Timeline играет."""
import json
import math
import struct
import wave

from PyQt6.QtGui import QColor

from pg_editor.core import presets, schema
from helpers import bare_scene
from test_engine import built, wait                              # noqa: F401
from test_input import live                                      # noqa: F401
from test_play import pause


def tone(path, seconds=3.0, rate=22050):
    with wave.open(str(path), "wb") as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(rate)
        file.writeframes(b"".join(struct.pack("<h", int(8000 * math.sin(index * 440 * math.tau / rate))) for index in range(int(seconds * rate))))


def bottom_white(image):
    height, width = image.height(), image.width()
    return sum(1 for x in range(width) for y in range(int(height * .75), height) if min(QColor(image.pixel(x, y)).getRgb()[:3]) > 200)


def fire(image):
    """Тёплые яркие точки: огонь. Небо голубое, земля зелёная — их не считает; нижняя часть — субтитры, там имя жёлтое."""
    return sum(1 for x in range(0, image.width(), 3) for y in range(0, int(image.height() * .7), 3)
               if (color := QColor(image.pixel(x, y))).red() > 225 and color.green() > 150 and color.blue() < color.red() - 40)


def sky_on_top(image):
    """Верх кадра «Сцены» — небо, а не полосы чужого кадра."""
    top = [QColor(image.pixel(x, 3)) for x in range(0, image.width(), 10)]
    return all(color.blue() >= color.red() for color in top)


@built
def test_edit_mode_timeline_drives_one_world(live, tmp_path):     # noqa: F811
    win, doc = live, live.doc
    bare_scene(win)                                               # пометки поверх кадра (их рисует движок) — не считать
    win.game_place.put(True)                                      # «Сцена» и Game рядом
    wait(lambda: win.game_view.image is not None and win.viewport.image is not None, 30000)
    tone(tmp_path / "Tone.wav")
    torch = presets.create(doc, "particles")
    values = schema.COMPONENT_PRESETS["ParticleSystem"]["fire"]
    doc.patch("x", "scene", torch, ["components", "ParticleSystem"], {**doc.data["scene"][torch]["components"]["ParticleSystem"], **values, "Rate": 400, "StartSize": 1.5})
    doc.patch("x", "scene", torch, ["components", "Transform", "Position"], [0, 1, 0])
    cut = {"format": 1, "length": 20, "tracks": [
        {"id": "say", "type": "Text", "clips": [{"start": 0, "length": 20, "speaker": "Пони", "text": "Привет"}]},
        {"id": "fx", "type": "Particles", "target": torch, "clips": [{"start": 5, "length": 10}]},
        {"id": "snd", "type": "Audio", "clips": [{"start": 0, "length": 20, "sound": "Tone.wav", "volume": .5}]}]}
    (tmp_path / "Cut.pgtimeline").write_text(json.dumps(cut))
    timeline = win.links.timelines                                # то, чем окно Timeline (оно на C#) показывает момент в сцене
    timeline.open(str(tmp_path / "Cut.pgtimeline"))
    heard = []
    win.engine.profile.connect(heard.append)
    win.engine.send(type="profile", on=True)

    def settle(time, frames=40):
        timeline.preview(cut, time)
        for _ in range(frames):
            pause(25)
            timeline.preview(cut, time)
    settle(1, 100)                                                # частицы, выпущенные до Timeline, догорают
    game, scene = win.game_view.image, win.viewport.image
    assert bottom_white(game) > 20 and bottom_white(scene) < bottom_white(game) / 4    # субтитры — UI: в Game, не в «Сцене»
    stopped = fire(game)
    assert stopped < 5, stopped                                   # клип частиц ещё не начался
    settle(8)
    assert fire(win.game_view.image) > 40, fire(win.game_view.image)       # клип идёт — огонь горит
    assert sky_on_top(win.viewport.image)                         # кадры двух окон не мешают друг другу
    assert not any(message.get("sounds") for message in heard[-3:])          # бегунок двигают руками — тихо
    clock = [8.0]

    def playing():                                                # играть: бегунок идёт, окно шлёт момент за моментом
        clock[0] += .03
        timeline.preview(cut, clock[0], playing=True)
        pause(25)
        return any(message.get("sounds", 0) >= 1 for message in heard[-5:])
    wait(playing, 15000)
    timeline.close_file()                                         # окно отпустило сцену: субтитров нет
    pause(600)
    wait(lambda: bottom_white(win.game_view.image) < 10, 10000)
