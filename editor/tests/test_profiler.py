from test_engine import built, wait
from test_play import build, errors, game, give_mover, pause, play, write  # noqa: F401

REPORT = {"frames": [8.0, 12.0], "parts": {"physics": [2.0, 3.0], "MySystem": [20.0, 40.0]}, "garbage": 2048, "heap": 5 << 20, "memory": 300 << 20,
          "collections": [1, 0, 0], "objects": 7, "draws": 11, "triangles": 12345, "buffers": 1 << 20, "textures": 2 << 20}


def names(panel):
    return [panel.table.topLevelItem(i).text(0) for i in range(panel.table.topLevelItemCount())]


def test_slowest_part_is_first(win):
    panel = win.profiler
    panel._show(REPORT)
    assert names(panel) == ["MySystem", "Физика"] and "10.0 мс" in panel.head.text() and "12 345" in panel.memory.text()
    panel._show({**REPORT, "parts": {"physics": [30.0, 30.0]}})         # системы больше нет
    assert names(panel) == ["Физика", "MySystem"] and panel.rows["MySystem"].text(1) == "0.00"
    panel.freeze.setChecked(True)
    panel._show({**REPORT, "frames": [99.0]})
    assert 99.0 not in panel.graph.frames
    panel.grab()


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
    assert sum(average for average, _worst in parts.values()) <= sum(heard[-1]["frames"]) / len(heard[-1]["frames"]) * 1.05     # ничего не посчитано дважды
    win.docks["profiler"].hide()
    pause(200)
    count = len(heard)
    pause(400)
    assert len(heard) <= count + 1
    win.play.stop()
    assert names(win.profiler) and not errors(win)
