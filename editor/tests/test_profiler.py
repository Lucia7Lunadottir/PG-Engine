from test_engine import built, wait
from test_play import build, errors, game, give_mover, pause, play, write  # noqa: F401

REPORT = {"frames": [8.0, 12.0], "parts": {"physics": [2.0, 3.0], "MySystem": [20.0, 40.0]}, "garbage": 2048, "heap": 5 << 20, "memory": 300 << 20,
          "collections": [1, 0, 0], "objects": 7, "draws": 11, "triangles": 12345, "buffers": 1 << 20, "textures": 2 << 20}


VIEW = "builtin:profiler"


def texts(view):
    return [d["text"] for d in view.picture.draws if d.get("text")]


def shown(win):
    """Окно «Профайлер» (оно на C#), его вкладка открыта."""
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    win.resize(1300, 900)
    win.show()
    win.docks["profiler"].show()
    win.docks["profiler"].raise_()
    return win.extensions.windows.views[VIEW]


@built
def test_window_shows_reports_slowest_first_and_freezes(game):     # noqa: F811
    """Окно в редакторе: отчёт игры → итог, список (самое долгое сверху, «остальное» видеокарты), память; «Заморозить» держит числа.
    Сами расчёты проверяет ProfilerTests на C#."""
    win = game
    view = shown(win)
    wait(lambda: any("Запусти игру" in t for t in texts(view)), 20000)
    parts = {"physics": [2.0, 3.0], "MySystem": [20.0, 40.0], "gpu": [12.0, 13.0], "gpu/total": [14.0, 15.0], "gpu/shadows": [6.0, 7.0], "gpu/grass": [5.0, 5.5]}
    win.profiler.take({**REPORT, "parts": parts})
    wait(lambda: "MySystem" in texts(view), 20000)
    seen = texts(view)
    whole = " ".join(seen)
    assert "10.0 мс" in whole and "упор" in whole and "в процессор" in whole               # итог: кадр и во что он упирается
    names = [t for t in seen if t in ("MySystem", "Физика", "Видеокарта: тени", "Видеокарта: трава", "Видеокарта: остальное", "Ожидание видеокарты и передача кадра")]
    assert names == ["MySystem", "Ожидание видеокарты и передача кадра", "Видеокарта: тени", "Видеокарта: трава", "Видеокарта: остальное", "Физика"]
    assert "20.00" in seen and "40.00" in seen and any("12 345" in t for t in seen)       # времена и строка памяти
    assert not any("gpu/total" in t for t in seen)
    freeze = next(d["box"] for d in view.picture.draws if d.get("text") == "Заморозить")
    at = (freeze[0] + freeze[2] / 2, freeze[1] + freeze[3] / 2)
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True})
    view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})
    pause(300)
    win.profiler.take({**REPORT, "parts": {"Другая": [77.0, 78.0]}})
    pause(700)
    assert "Другая" not in texts(view) and "MySystem" in texts(view)                       # заморожено: числа те же
    assert win.profiler.waiting == []                                                      # но отчёты окно забирает — они не копятся
    assert not errors(win), errors(win)


@built
def test_real_game_tells_where_time_goes(game):     # noqa: F811
    win = game
    write(win, "System.Threading.Thread.Sleep(12);")
    build(win)
    give_mover(win)
    heard = []
    play(win)
    win.play.session.profile.connect(heard.append)
    pause(300)
    assert not heard                # профайлер не виден — игра ничего не считает
    win.docks["profiler"].show()
    win.docks["profiler"].raise_()
    wait(lambda: len(heard) > 3)
    parts = heard[-1]["parts"]
    systems = {n: v for n, v in parts.items() if n not in ("physics", "draw", "gpu", "input", "cameras")}
    slow = max(systems, key=lambda n: systems[n][0])               # рисование зависит от нагрузки машины: с ним не сравниваем
    assert slow == "Mover.Update" and parts[slow][0] > 10, parts    # спит именно её система, и профайлер это видит
    assert {"physics", "draw", "gpu", "input", "cameras"} <= parts.keys() and heard[-1]["draws"] > 0 and heard[-1]["memory"] > 1 << 20
    on_cpu = [average for name, (average, _worst) in parts.items() if not name.startswith("gpu/")]
    assert sum(on_cpu) <= sum(heard[-1]["frames"]) / len(heard[-1]["frames"]) * 1.05     # ничего не посчитано дважды
    wait(lambda: {"gpu/total", "gpu/shadows", "gpu/opaque", "gpu/occlusion"} <= heard[-1]["parts"].keys())     # видеокарта по частям
    gpu = heard[-1]["parts"]
    assert any(n.startswith("gpu/opaque/") for n in gpu), gpu       # непрозрачное — по моделям
    assert sum(v[0] for n, v in gpu.items() if n.startswith("gpu/") and n.count("/") == 1 and n != "gpu/total") <= gpu["gpu/total"][0] * 1.5, gpu
    view = win.extensions.windows.views[VIEW]
    wait(lambda: "процессор:" in " ".join(texts(view)), 20000)       # окно показывает итог идущей игры: видеокарта и процессор
    assert "Mover.Update" in texts(view)
    win.docks["profiler"].hide()
    pause(200)
    count = len(heard)
    pause(400)
    assert len(heard) <= count + 1
    win.play.stop()
    assert "Mover.Update" in texts(view) and not errors(win)         # игра остановлена — последние числа остались на экране
