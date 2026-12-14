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

Что показал 16.12.2026 (RTX 4060, проверочная копия), `PG_MEASURE_SPEED=30 PG_MEASURE_ROUNDS=200`, набор `moving`:
  до правок   — кадр 4,6 мс, худший 55 мс, мусор 1632 КБ за кадр, сборок мусора 208/135/17; пересборка: make 1,9–2,8 с, links 2,5–3,5 с
                (на всех 16 ядрах), 256 тысяч кластеров;
  после       — кадр 3,9 мс, худший 32 мс, мусор 758 КБ за кадр, сборок 98/88/20; пересборка: make 1,2 с, links 3,8 с (на 4 ядрах из 16).
Худший кадр — это пауза сборщика мусора: с большим молодым поколением (DOTNET_GCgen0size) сборок меньше, а пауза 184 мс.
Кто ещё сорит (на три пересборки): Vector3[] 416 МБ, UInt32[] 176 (BoxScene), Bit[] 172 (списки кусков кластера), Int32[] 163,
строки таблицы 153, Vector4[] 152.
Первый замер этого файла был с коробкой Light Probes по умолчанию (20 м): слой один, таблица строилась один раз, и повторные
пересборки в него не попадали.
"""
import json
import os

import numpy as np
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
    x, z = np.meshgrid(np.linspace(0, 12, side), np.linspace(0, 12, side))
    return (np.sin(x) * np.cos(z * 1.3) * 18 + np.sin(x * 4.1 + z * 3.3) * 2.5).astype(np.float32)


@pytest.mark.parametrize("what", ["still", "moving", "moving-no-probes", "moving-no-grass"])
def test_measure(game, what, tmp_path):     # noqa: F811
    win = game
    speed = float(os.environ.get("PG_MEASURE_SPEED", 6))            # метров в секунду: быстрее — чаще пересборка таблицы
    rounds = int(os.environ.get("PG_MEASURE_ROUNDS", 24))           # сколько сообщений профайлера ждать
    write(win, f"transform.Position.Z -= {speed}f * time.Delta;")
    build(win)
    grass = {} if "no-grass" in what else {"Grass": {"Layer": 1, "Density": 15.0, "Height": 1.4, "Distance": 75.0}}
    add(win, "terrain", Terrain={"Size": 1000.0, "Resolution": "1025", "Heights": land_code.encoded(hills(1025))}, **grass)
    add(win, "water")
    add(win, "empty", VolumetricFog={"Density": 0.02, "LightRays": True})
    if "no-probes" not in what:
        # коробка на всю землю: с коробкой по умолчанию (20 м) слой один и стоит на месте — таблица строится один раз,
        # и повторные пересборки (то, на что она жаловалась) в замер не попадают
        add(win, "light_probes", LightProbes={"Mode": "Realtime", "Size": [1000.0, 60.0, 1000.0]})
    if what.startswith("moving"):
        camera = next(i for i, e in win.doc.data["scene"].items() if "Camera" in e["components"])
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
    frame = sum(sum(h["frames"]) / len(h["frames"]) for h in rows) / len(rows)
    worst = max(max(h["frames"]) for h in rows)
    draw = sum(h["parts"].get("draw", [0])[0] for h in rows) / len(rows)
    types = {}
    for h in rows:
        for name, kb in h.get("garbage_types", []):
            types[name] = types.get(name, 0) + kb
    top = sorted(types.items(), key=lambda kv: -kv[1])[:8]
    print("\nPERF", what, json.dumps({"frame_ms": round(frame, 2), "worst_ms": round(worst, 1), "draw_cpu_ms": round(draw, 2),
          "garbage_kb_per_frame": sum(h["garbage"] for h in rows) // len(rows) // 1024, "collections": rows[-1]["collections"],
          "draws": rows[-1]["draws"], "types_kb_total": [(n[:70], k) for n, k in top]}, ensure_ascii=False))
    times = [x for _l, x in getattr(win, "lines", []) if "cluster times" in x]
    print("TIMES", what, len(times), times[:8])
    win.play.stop()
