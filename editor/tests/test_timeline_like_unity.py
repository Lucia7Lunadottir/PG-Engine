"""Окно Timeline — на C# (engine/src/PG.Editor/Timeline), как Timeline в Unity (её 14.12: «нет кнопок создания клипа, нет
контекстного меню, нет видимости Blend… не выглядит как Unity Timeline», «планировали уйти в C# полностью»).
Здесь — окно в редакторе: тот же файл, мышь, «Свойства» клипа, отмена, проигрывание, Director. Правки и рисование
проверяют тесты на C#: engine/tests/PG.Editor.Tests/TimelineDocumentTests.cs и TimelineStripTests.cs."""
import json

from PyQt6.QtWidgets import QApplication

from pg_editor.core import component_ops, presets
from test_engine import built, wait
from test_play import game, pause  # noqa: F401

VIEW = "builtin:timeline"
RULER, ROW, NAMES = 28, 34, 290         # размеры ленты: StripLayout.cs


@built
def test_timeline_window_edits_the_open_file(game, tmp_path):     # noqa: F811
    """Вкладка «Timeline» — лента, которую разложил PG UI. Показывает открытый файл; щелчок по «＋» в шапке дорожки ставит
    клип — файл на диске меняется; Ctrl+Z возвращает; щелчок по клипу — его «Свойства»; пробел — играть."""
    import os
    win = game
    view_name = VIEW
    wait(lambda: view_name in win.extensions.windows.docks, 30000)
    box = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", box, ["name"], "Pony")
    path = tmp_path / "Cut.pgtimeline"
    path.write_text(json.dumps({"format": 1, "length": 12, "tracks": [
        {"id": "a", "type": "Animation", "name": "Тело", "target": box, "clips": [
            {"start": 0.5, "length": 3, "clip": "Hero.glb#Walk", "blendIn": 0.9, "blendInCurve": "OutBounce"},
            {"start": 2.6, "length": 3.2, "clip": "Hero.glb#Run"},
            {"start": 6.5, "length": 2.5, "clip": "Hero.glb#Jump", "blendOut": 1.2, "blendOutCurve": "Linear"}]},
        {"id": "o", "type": "Animation", "name": "Override", "target": box, "override": True, "clips": [{"start": 3, "length": 2, "clip": "Hero.glb#Wave", "blendIn": .4, "blendOut": .4}]},
        {"id": "s", "type": "Audio", "name": "Музыка", "muted": True, "clips": [{"start": 0, "length": 9, "sound": "Sounds/Theme.ogg"}]},
        {"id": "t", "type": "Tween", "name": "Полёт", "target": box, "locked": True, "clips": [{"start": 4, "length": 3, "to": {"position": [0, 5, 0]}}]},
        {"id": "p", "type": "Property", "name": "Свет", "field": "Light.Intensity", "keys": [{"time": 1, "value": [1, 0, 0]}, {"time": 5, "value": [4, 0, 0]}]},
        {"id": "g", "type": "Signal", "name": "Сигналы", "signals": [{"time": 2, "method": "Door.Open"}]}]}))
    win.links.timelines.open(str(path))
    dock = win.extensions.windows.docks[view_name]
    dock.setFloating(True)
    dock.resize(1500, 420)
    dock.show()
    view = win.extensions.windows.views[view_name]
    texts = lambda: [d["text"] for d in view.picture.draws if d.get("text")]       # noqa: E731
    wait(lambda: "Hero.glb#Run" in texts() and "Pony" in texts() and "Музыка" in texts(), 30000)
    pause(400)
    if os.environ.get("PG_SHOT"):
        dock.grab().save(os.environ["PG_SHOT"])
    assert "Cut" in texts()                                       # имя файла на полоске
    # «＋» в шапке второй дорожки (Override): клип встаёт на бегунок, в начало
    bar = min(d["box"][1] for d in view.picture.draws if d.get("text") == "1")      # верх ленты: отметка «1» линейки (ноль есть и в поле времени)
    x, y = NAMES - 10 - 2 * 22 - 8, bar - 2 + RULER + ROW * 1 + ROW / 2
    view.said.emit({"type": "mouse", "x": x, "y": y, "held": True})
    view.said.emit({"type": "mouse", "x": x, "y": y, "held": False})
    def clips():
        """Клипы второй дорожки в файле; файл в этот миг пишут — пусто."""
        try:
            return json.loads(path.read_text())["tracks"][1]["clips"]
        except ValueError:
            return []
    wait(lambda: len(clips()) == 2, 20000)
    assert sorted(c["start"] for c in clips()) == [0, 3]
    # Ctrl+Z — окну Timeline (у него своя отмена), а не меню редактора
    view.said.emit({"type": "mouse", "x": NAMES + 200, "y": y, "held": False})
    view.said.emit({"type": "key", "key": "z", "ctrl": True})
    wait(lambda: len(clips()) == 1, 20000)
    assert view.keys.own and "Delete" in view.keys.wanted          # Delete — удалить клип, а не объект сцены
    # щелчок по клипу Run (дорожка «Тело») — справа его «Свойства»; правка поля пишется в файл
    run_at = (NAMES + 4.2 * 80, bar - 2 + RULER + ROW / 2)
    view.said.emit({"type": "mouse", "x": run_at[0], "y": run_at[1], "held": True})
    view.said.emit({"type": "mouse", "x": run_at[0], "y": run_at[1], "held": False})
    wait(lambda: "Speed" in texts() and "Loop" in texts() and "Blend In Curve" in texts(), 20000)
    pause(300)
    if os.environ.get("PG_SHOT"):
        dock.grab().save(os.environ["PG_SHOT"].replace(".png", "_form.png"))
    # пробел — играть: бегунок пошёл (секунда на полоске растёт), ещё пробел — пауза
    clock = lambda: next((float(t.replace(",", ".")) for t in texts() if t.replace(",", ".").replace(".", "").isdigit() and "." in t.replace(",", ".")), 0.0)   # noqa: E731
    view.said.emit({"type": "key", "key": "Space"})
    wait(lambda: view.always, 20000)
    wait(lambda: clock() > 0.2, 20000)
    view.said.emit({"type": "key", "key": "Space"})
    wait(lambda: not view.always, 20000)
    # клип Tween (дорожка «Полёт»): галочка «Конец — ручками в „Сцене“» отдаёт ручки сцены концу клипа
    tween_at = (NAMES + 5.0 * 80, bar - 2 + RULER + ROW * 3 + ROW / 2)
    view.said.emit({"type": "mouse", "x": tween_at[0], "y": tween_at[1], "held": True})
    view.said.emit({"type": "mouse", "x": tween_at[0], "y": tween_at[1], "held": False})
    label = lambda: next((d["box"] for d in view.picture.draws if d.get("text", "").startswith("Конец — ручками")), None)     # noqa: E731
    wait(lambda: label() is not None, 20000)
    pause(200)
    assert win.viewport.context.tween is None
    win.links.timelines.tween_end(3, 0, True)                     # то же делает галочка: команда timeline_tween_end
    assert win.viewport.context.tween is not None and win.viewport.context.tween.entity == box
    win.viewport.context.tween.begin("Place")
    win.viewport.context.tween.drag("Place", {"shift": [0.0, 2.0, 0.0]})        # потянули ручку вверх на два метра
    moved = lambda: json.loads(path.read_text())["tracks"][3]["clips"][0]["to"]["position"]    # noqa: E731
    wait(lambda: moved() == [0.0, 7.0, 0.0], 20000)
    wait(lambda: not win.extensions.busy, 20000)
    view.said.emit({"type": "mouse", "x": tween_at[0], "y": tween_at[1], "held": False})
    view.said.emit({"type": "key", "key": "z", "ctrl": True})       # окно Timeline подхватило правку ручкой — и отменяет её
    wait(lambda: moved() == [0, 5, 0], 20000)


@built
def test_selecting_a_director_shows_its_timeline(game, tmp_path):     # noqa: F811
    """Её 14.12: «Странно, что выделить Director не показывает Timeline». Выделили объект с Director — окно Timeline
    (если оно на виду) открывает его файл; объект без Director окно не трогает."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.docks, 30000)
    for name in ("Intro", "Outro"):
        (tmp_path / f"{name}.pgtimeline").write_text(json.dumps({"format": 1, "length": 3, "tracks": [
            {"id": "t", "type": "Text", "name": name, "clips": []}]}))
    first, second, plain = (presets.create(win.doc, "empty") for _ in range(3))
    for item, file in ((first, "Intro.pgtimeline"), (second, "Outro.pgtimeline")):
        component_ops.add(win.doc, [item], "Director")
        win.doc.patch("x", "scene", item, ["components", "Director", "Timeline"], file)
    win.doc.select("scene", [])
    link = win.links.timelines
    view = win.extensions.windows.views[VIEW]
    texts = lambda: [d["text"] for d in view.picture.draws if d.get("text")]       # noqa: E731
    win.show()
    win.docks["timeline"].show()
    win.docks["timeline"].raise_()
    QApplication.processEvents()
    assert link.path is None
    win.doc.select("scene", [first])
    assert link.path == tmp_path / "Intro.pgtimeline" and link.director == first
    wait(lambda: "Intro" in texts(), 20000)                       # окно на C# показало этот файл
    win.doc.select("scene", [plain])                              # обычный объект: Timeline остаётся открытым
    assert link.path == tmp_path / "Intro.pgtimeline"
    win.doc.select("scene", [second])
    assert link.path == tmp_path / "Outro.pgtimeline" and link.director == second
    wait(lambda: "Outro" in texts(), 20000)
    win.docks["animation"].raise_()                               # вкладка «Анимация» закрыла окно Timeline — выделение его не трогает
    QApplication.processEvents()
    win.doc.select("scene", [first])
    assert link.path == tmp_path / "Outro.pgtimeline"
    win.docks["timeline"].raise_()                                # вернулись на вкладку — показывает Timeline выделенного
    QApplication.processEvents()
    wait(lambda: link.path == tmp_path / "Intro.pgtimeline", 20000)
