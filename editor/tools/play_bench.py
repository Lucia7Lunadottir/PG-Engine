"""
Замер Play без окна (docs/dev/updates/7-graphics.md, «Как проверить свою правку»): редактор без окна запускает игру на
сцене и просит кадры Full HD подряд, как окно «Игра», и печатает время кадра, части кадра и счётчики профайлера.

    python3 editor/tools/play_bench.py <корень репозитория движка> <секунд всего> <секунд «начала»>

Переменные: PG_PROJECT — папка Assets проекта, PG_SCENE — сцена в ней (Scenes/Main.pgscene); PG_DUMP=1 — все части
кадра с тенями; PG_SHOTS=20,35 и PG_SHOT_DIR — снимки кадра на этих секундах; PG_REFLECT=Full — включить отражения
(только в памяти); PG_SILENT=0 — журнал движка. Сам проект не меняется, но готовые шейдеры движок дописывает
в его Library/Shaders.
"""
import json, os, statistics, sys, time
root, total, warm = sys.argv[1], float(sys.argv[2]), float(sys.argv[3])
os.environ["QT_QPA_PLATFORM"] = "offscreen"; os.environ["PG_SILENT"] = os.environ.get("PG_SILENT","1")
sys.path.insert(0, os.path.join(root, "editor"))
from PyQt6.QtWidgets import QApplication
app = QApplication([])
from PyQt6.QtCore import QTimer
from pg_editor.core.document import Document
from pg_editor.engine import scripts
from pg_editor.engine.play import PlaySession
project = os.environ.get("PG_PROJECT", "/mnt/Main/Git Projects/Peace in the Abyss PG/Assets")
scripts.load_components(project)
doc = Document(); doc.load(os.path.join(project, os.environ.get("PG_SCENE", "Scenes/Main.pgscene")))
if os.environ.get("PG_REFLECT"):
    doc.data["scene"]["zzreflecttest"] = {"name": "Reflect test", "parent": None, "active": True, "folder": False, "order": 9999,
        "components": {"Transform": {"Position": [0, 0, 0], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]}, "PostProcessing": {"Reflections": os.environ["PG_REFLECT"]}}}
    print("REFLECT set")
session = PlaySession(doc, scripts.game_dll(project), project)
reports, frames, t0 = [], [0], [None]
shots = [float(x) for x in os.environ.get("PG_SHOTS", "").split(",") if x]
def ask(image=None):
    frames[0] += 1
    if image is not None and shots and t0[0] and time.time() - t0[0] >= shots[0]:
        image.save(os.path.join(os.environ["PG_SHOT_DIR"], f"shot_{shots.pop(0):04.0f}.png"))
    session.request("game", width=1920, height=1080, shown=[1280, 720])
session.game_frame.connect(ask)
session.profile.connect(lambda report: reports.append((time.time() - t0[0], report)))
def ready(_):
    t0[0] = time.time(); session.send(type="profile", on=True); ask()
session.ready.connect(ready)
session.printed.connect(lambda line: print("LOG", line)); session.error.connect(lambda message: print("ERR", message))
T_START=time.time(); first=[None]
session.game_frame.connect(lambda *_: first[0] is None and (first.__setitem__(0, time.time()), print(f'FIRST frame {time.time()-T_START:.1f} s')))
session.ready.connect(lambda *_: print(f'READY {time.time()-T_START:.1f} s'))
session.start()
QTimer.singleShot(int(total * 1000) + 15000, app.quit)
app.exec()
session.stop()
def summary(part):
    frame_times = [x for _, part_report in part for x in part_report["frames"]]
    if not frame_times: return "нет кадров"
    parts = {}
    for _, report in part:
        for item_key, item_value in report["parts"].items(): parts.setdefault(item_key, []).append(item_value[0])
    top = sorted(((sum(part_times)/len(part_times), part_key) for part_key, part_times in parts.items() if not part_key.startswith("draw/")), reverse=True)[:8]
    return (f"медиана {statistics.median(frame_times):.1f} мс, среднее {sum(frame_times)/len(frame_times):.1f}, худший {max(frame_times):.0f}, кадров {len(frame_times)}\n    "
            + ", ".join(f"{part_name} {average:.1f}" for average, part_name in top))
print("ROOT", root, "кадров всего", frames[0])
print("начало:", summary([report for report in reports if report[0] < warm]))
print("ровно :", summary([report for report in reports if report[0] >= warm]))
last = reports[-1][1] if reports else {}
print("в конце: tris", last.get("triangles"), "draws", last.get("draws"), "light", last.get("light"), "views", last.get("views"))
for seconds, profile_report in reports[::6]:
    print(f"  t={seconds:5.1f} tris={profile_report.get('triangles')} draws={profile_report.get('draws')} occ={profile_report.get('occlusion')}")
ds = [report.get("draws") for _, report in reports if report.get("draws")]
print("DRAWS_MIN", min(ds) if ds else "")
if os.environ.get("PG_DUMP"):
    sh = [report for _, report in reports if (report.get("occlusion") or {}).get("shadows_last")]
    profile_report = sh[-1] if sh else reports[-1][1]
    print("KEYS", sorted(profile_report.keys()))
    print("VIEWS", profile_report.get("views"))
    for key, value in sorted(profile_report["parts"].items(), key=lambda kv: -kv[1][0])[:40]: print("  ", key, value)
for seconds, profile_report in reports[-40::5]: print("V", round(seconds), profile_report.get("views","")[:90])
if os.environ.get("PG_LIGHT"):
    for seconds, profile_report in reports[::max(1, len(reports) // 25)]:
        print(f"L {seconds:6.1f} {profile_report.get('light')} views={str(profile_report.get('views'))[:40]}")
