"""Её 14.12: «Terrain наш неоптимизирован». Её земля — 1000 м, сетка 1025: 256 кусков, 115 вызовов рисования, 5 мс процессора
на кадр (RTX 4060). Теперь куски — деревом: вдали большие, рядом мелкие; в кадре их десятки при любом размере земли."""
import numpy

from pg_editor.core import presets, schema
from pg_editor.core.land import terrain as land_code
from test_engine import built, wait
from test_play import build, errors, game, pause, play, write  # noqa: F401


def hills(side):
    x, z = numpy.meshgrid(numpy.linspace(0, 12, side), numpy.linspace(0, 12, side))
    return (numpy.sin(x) * numpy.cos(z * 1.3) * 18 + numpy.sin(x * 4.1 + z * 3.3) * 2.5).astype(numpy.float32)


def profile_of(win, values):
    """Запустить игру с такой землёй и вернуть устоявшийся отчёт профайлера."""
    item = presets.make(win.doc, "terrain")
    item["components"].setdefault("Terrain", schema.defaults(schema.COMPONENTS["Terrain"])).update(values)
    presets.add(win.doc, item)
    pause(500)
    heard = []
    play(win)
    win.play.session.profile.connect(heard.append)
    win.docks["profiler"].show()
    win.docks["profiler"].raise_()
    wait(lambda: len(heard) > 8, 120000)
    return heard[-1]


@built
def test_big_land_is_drawn_with_few_chunks(game):     # noqa: F811
    win = game
    write(win, "")
    build(win)
    last = profile_of(win, {"Size": 1000.0, "Resolution": "1025", "Heights": land_code.encoded(hills(1025))})
    assert last["draws"] < 70, last["draws"]               # было 117: по вызову на каждый из 256 кусков в кадре и в тенях
    assert last["triangles"] < 150_000, last["triangles"]  # подробность та же: вдали земля не стала тяжелее
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_small_land_is_drawn_as_before(game):     # noqa: F811
    win = game
    write(win, "")
    build(win)
    last = profile_of(win, {})
    assert last["draws"] <= 26 and last["triangles"] < 45_000, (last["draws"], last["triangles"])
    assert not errors(win), errors(win)
    win.play.stop()
