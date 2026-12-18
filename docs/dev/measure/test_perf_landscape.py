"""Замер, не тест: сцена как у неё 15.12 — земля 1000 м с холмами, трава, вода, туман, Light Probes Realtime; камера едет.
Печатает длину кадра, худший кадр, «рисование: процессор», мусор за кадр и кто сорит.

Как запустить (в проверочной копии, не в репозитории):
    sh ~/.cache/pg-engine-check/sync.sh work
    cp docs/dev/measure/test_perf_landscape.py ~/.cache/pg-engine-check/work/editor/tests/
    cd ~/.cache/pg-engine-check/work/editor
    PG_LIGHT_TIMES=1 python3 -m pytest -q -s -p no:cacheprovider --basetemp=/tmp/claude-1000/pgg tests/test_perf_landscape.py | grep -E "PERF|TIMES"
    rm -rf /tmp/claude-1000/pgg
PG_MEASURE_SPEED=30 PG_MEASURE_ROUNDS=80 — лететь быстрее и дольше: в замер попадёт несколько пересборок, а не одна первая.
PG_LIGHT_TIMES=1 — движок пишет, сколько стоила каждая пересборка таблицы живого света («cluster times»).

PG_MEASURE_SIZE=2560x1400 — размер окна редактора, как её экран (окно игры выйдет 2054×938): в маленьком окне цену видеокарты не видно.
PG_MEASURE_SHOT=/путь/снимок.png — сохранить окно игры в конце замера.
PG_MEASURE_AWAY=120 — поставить камеру в 120 м от начала сцены. В начале траву закрывает стандартная плоскость Ground, и трава
там «дешёвая»: мерить цену травы только в стороне. PG_MEASURE_HILLS=0 — плоская земля.
Строка PARTS — части кадра, мс: «gpu/opaque/other» — это трава в проходе непрозрачного, «gpu/plasma» — лучи живого света.

Что показал 15.12.2026 (RTX 4060, проверочная копия, окно игры 2054×938, PG_MEASURE_SPEED=8):
  набор moving:   было кадр 13,2 мс, худший 103 мс, мусор 1467 КБ за кадр; стало кадр 8–9 мс, худший 75–80 мс, мусор ~1150 КБ;
  набор still:    мусор 582 → ~110 КБ за кадр (первые секунды после Play точки света досчитываются порциями);
  moving-no-probes (без Light Probes): кадр 4,0 мс, худший 16 мс, мусор 20 КБ — вот сколько стоит живой свет.
Трава со светом точек (стоя, PG_MEASURE_AWAY=120): 5,7 мс видеокарты против 1,3 мс без Light Probes. До пометки травы «листвой»
(GrassField.Paintwork) в движении было 7,8 мс. Опыт: читать для травы одну ближайшую точку вместо четырёх — 3,25 мс, но свет на
траве ложится клетками; в код не внесено, это её решение.
16.12.2026: свет точек у травы считается в вершинах (LightSimpleAmbient.VSMain, PgSolid = 3). Стоя, PG_MEASURE_AWAY=120,
окно игры 1902×938, по два прогона: «gpu/opaque/other» 6,4–6,7 → 1,7–1,8 мс. Снимки «до» и «после» (PG_MEASURE_SHOT) отличаются
меньше, чем два снимка «до» между собой (ветер).
Худший кадр — пауза сборщика мусора: с большим молодым поколением (DOTNET_GCgen0size) сборок меньше, а пауза 184 мс.
Кто ещё сорит в движении: Vector3[] и Bit[] (полная пересборка кластеров, 256 тысяч штук), UInt32[] (BoxScene), строки таблицы.
"""
import json
import os

import numpy
import pytest

from pg_editor.core import presets, schema
from pg_editor.core.land import terrain as land_code
from test_engine import wait
from test_play import build, game, pause, play, write  # noqa: F401

MOVE = "public partial struct Glider : IComponent { void Update(ref Transform t, float delta) { t.Position += new System.Numerics.Vector3(0, 0, -6f * delta); } }"


def add(win, preset, **components):
    item = presets.make(win.doc, preset)
    for name, values in components.items():
        item["components"].setdefault(name, schema.defaults(schema.COMPONENTS[name])).update(values)
    return presets.add(win.doc, item)


def hills(side):
    x, z = numpy.meshgrid(numpy.linspace(0, 12, side), numpy.linspace(0, 12, side))
    return (numpy.sin(x) * numpy.cos(z * 1.3) * 18 + numpy.sin(x * 4.1 + z * 3.3) * 2.5).astype(numpy.float32)


@pytest.mark.parametrize("what", ["still", "moving", "moving-no-probes", "moving-no-grass"])
def test_measure(game, what, tmp_path):     # noqa: F811
    win = game
    if os.environ.get("PG_MEASURE_SIZE"):                        # размер окна редактора: «2560x1400» — как на её экране
        wide, tall = (int(part) for part in os.environ["PG_MEASURE_SIZE"].split("x"))
        win.resize(wide, tall)
    speed = float(os.environ.get("PG_MEASURE_SPEED", 6))            # метров в секунду: быстрее — чаще пересборка таблицы
    rounds = int(os.environ.get("PG_MEASURE_ROUNDS", 24))           # сколько сообщений профайлера ждать
    write(win, f"transform.Position.Z -= {speed}f * time.Delta;")
    build(win)
    grass = {} if "no-grass" in what else {"Grass": {"Layer": 1, "Density": 15.0, "Height": 1.4, "Distance": 75.0}}
    add(win, "terrain", Terrain={"Size": 1000.0, "Resolution": "1025", "Heights": land_code.encoded(hills(1025) * float(os.environ.get("PG_MEASURE_HILLS", 1)))}, **grass)
    add(win, "water")
    add(win, "empty", VolumetricFog={"Density": 0.02, "LightRays": True})
    if "no-probes" not in what:
        # коробка на всю землю: с коробкой по умолчанию (20 м) слой один и стоит на месте — таблица строится один раз,
        # и повторные пересборки (то, на что она жаловалась) в замер не попадают
        add(win, "light_probes", LightProbes={"Mode": "Realtime", "Size": [1000.0, 60.0, 1000.0]})
    if os.environ.get("PG_MEASURE_AWAY"):                        # поставить камеру в стороне от начала: стоя, но в другом месте земли
        camera = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Camera" in entity["components"])
        place = list(win.doc.data["scene"][camera]["components"]["Transform"]["Position"])
        place[2] -= float(os.environ["PG_MEASURE_AWAY"])
        win.doc.patch("x", "scene", camera, ["components", "Transform", "Position"], place)
    if what.startswith("moving"):
        camera = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if "Camera" in entity["components"])
        win.doc.select("scene", [camera])
        win.inspector.add_component("Mover")
    pause(1000)
    heard = []
    play(win)
    win.play.session.profile.connect(heard.append)
    win.docks["profiler"].show()
    win.docks["profiler"].raise_()
    wait(lambda: len(heard) > rounds, 600000)
    rows = heard[8:]
    frame = sum(sum(row["frames"]) / len(row["frames"]) for row in rows) / len(rows)
    worst = max(max(row["frames"]) for row in rows)
    draw = sum(row["parts"].get("draw", [0])[0] for row in rows) / len(rows)
    types = {}
    for row in rows:
        for name, kb in row.get("garbage_types", []):
            types[name] = types.get(name, 0) + kb
    top = sorted(types.items(), key=lambda kv: -kv[1])[:8]
    print("\nPERF", what, json.dumps({"frame_ms": round(frame, 2), "worst_ms": round(worst, 1), "draw_cpu_ms": round(draw, 2),
          "garbage_kb_per_frame": sum(row["garbage"] for row in rows) // len(rows) // 1024, "collections": rows[-1]["collections"],
          "draws": rows[-1]["draws"], "types_kb_total": [(type_name[:70], kilobytes) for type_name, kilobytes in top]}, ensure_ascii=False))
    names = sorted({name for row in rows for name in row["parts"]})
    parts = {name: round(sum(row["parts"].get(name, [0])[0] for row in rows) / len(rows), 2) for name in names}
    view = win.game_view
    print("PARTS", what, f"{view.width()}x{view.height()}", json.dumps(parts, ensure_ascii=False), {kilobytes: rows[-1][kilobytes] for kilobytes in rows[-1] if kilobytes not in ("frames", "parts", "garbage_types", "garbage")})
    times = [x for _l, x in getattr(win, "lines", []) if "cluster times" in x]
    print("TIMES", what, len(times), times[:8])
    if os.environ.get("PG_MEASURE_SHOT"):                        # снимок окна игры в конце замера: сравнить вид «до» и «после» глазами
        view.image.save(os.environ["PG_MEASURE_SHOT"])
    win.play.stop()
