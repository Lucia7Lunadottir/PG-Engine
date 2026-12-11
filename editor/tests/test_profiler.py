from test_engine import built, wait
from test_play import build, errors, game, give_mover, pause, play, write  # noqa: F401

REPORT = {"frames": [8.0, 12.0], "parts": {"physics": [2.0, 3.0], "MySystem": [20.0, 40.0]}, "garbage": 2048, "heap": 5 << 20, "memory": 300 << 20,
          "collections": [1, 0, 0], "objects": 7, "draws": 11, "triangles": 12345, "buffers": 1 << 20, "textures": 2 << 20}


def names(panel):
    return [panel.table.topLevelItem(i).text(0) for i in range(panel.table.topLevelItemCount())]


def test_gpu_parts_and_where_the_frame_is_stuck(win):
    """Steam Deck: видеокарта занята, процессор стоит — профайлер так и говорит."""
    panel = win.profiler
    parts = {"physics": [1.0, 1.0], "Mover.Update": [1.0, 2.0], "gpu": [12.0, 13.0], "gpu/total": [14.0, 15.0], "gpu/shadows": [6.0, 7.0], "gpu/grass": [5.0, 5.5]}
    panel._show({**REPORT, "parts": parts})
    assert "в видеокарту" in panel.head.text() and "14.0" in panel.head.text()
    assert names(panel)[1:4] == ["Видеокарта: тени", "Видеокарта: трава", "Видеокарта: остальное"] and "gpu/total" not in panel.rows
    panel._show({**REPORT, "parts": {"Mover.Update": [20.0, 20.0], "gpu/total": [3.0, 3.0]}})
    assert "в процессор" in panel.head.text()


def test_opaque_is_split_by_model_and_the_list_adds_up(win):
    """Её 11.12: «что значит непрозрачное? профайлер неполный» — внутри строки видно, какие модели его едят; чего нет в списке — «остальное»."""
    panel = win.profiler
    panel._show({**REPORT, "parts": {"gpu/total": [20.0, 21.0], "gpu/opaque": [10.0, 11.0], "gpu/shadows": [3.0, 3.0],
                                     "gpu/opaque/Pine_Tree_2": [2.0, 3.0], "gpu/opaque/Grass_2C": [6.0, 7.0], "gpu/opaque/land": [1.0, 1.0]}})
    assert names(panel)[0].startswith("Видеокарта: непрозрачное") and "Видеокарта: остальное" in names(panel)
    assert panel.rows["gpu/rest"].text(1) == "7.00"                  # 20 − 10 − 3: модели внутри непрозрачного второй раз не считаются
    top = panel.table.topLevelItem(0)
    assert [top.child(i).text(0) for i in range(top.childCount())] == ["Grass_2C", "Pine_Tree_2", "Земля"]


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
    on_cpu = [average for name, (average, _worst) in parts.items() if not name.startswith("gpu/")]
    assert sum(on_cpu) <= sum(heard[-1]["frames"]) / len(heard[-1]["frames"]) * 1.05     # ничего не посчитано дважды
    wait(lambda: {"gpu/total", "gpu/shadows", "gpu/opaque", "gpu/occlusion"} <= heard[-1]["parts"].keys())     # видеокарта по частям
    gpu = heard[-1]["parts"]
    assert any(n.startswith("gpu/opaque/") for n in gpu), gpu       # непрозрачное — по моделям
    assert sum(v[0] for n, v in gpu.items() if n.startswith("gpu/") and n.count("/") == 1 and n != "gpu/total") <= gpu["gpu/total"][0] * 1.5, gpu
    assert "Видеокарта:" in win.profiler.head.text() and "процессор" in win.profiler.head.text()
    win.docks["profiler"].hide()
    pause(200)
    count = len(heard)
    pause(400)
    assert len(heard) <= count + 1
    win.play.stop()
    assert names(win.profiler) and not errors(win)
