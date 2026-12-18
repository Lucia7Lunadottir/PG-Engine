import json, time, cProfile, pstats, io
from test_engine import built, wait
from test_play import pause, game   # noqa: F401
from test_menu_parts import MENU


@built
def test_select_lag(game):          # noqa: F811
    from pg_editor.core import prefabs
    from PyQt6.QtWidgets import QApplication
    win, doc = game, game.doc
    prefabs.instantiate(doc, "Prefabs/Menu – Canvas.pgprefab", json.load(open(MENU, encoding="utf-8")))
    pause(8000)
    scene = doc.data["scene"]
    buttons = [k for k, v in scene.items() if "ButtonLooks" in v["components"]][:4]
    plain = [k for k, v in scene.items() if v["name"] in ("Camera", "Light")]
    for label, ids in (("plain", plain), ("buttons", buttons)):
        total = []
        for one in ids * 3:
            t = time.perf_counter()
            doc.select("scene", [one])
            for _ in range(30):
                QApplication.processEvents()
                time.sleep(0.01)
            total.append((time.perf_counter() - t) * 1000 - 300)
        print("SELECT", label, [round(x) for x in total])
    pr = cProfile.Profile(); pr.enable()
    for one in buttons:
        doc.select("scene", [one])
        for _ in range(30):
            QApplication.processEvents()
            time.sleep(0.01)
    pr.disable()
    s = io.StringIO(); pstats.Stats(pr, stream=s).sort_stats("tottime").print_stats(15); print(s.getvalue()[:3500])
