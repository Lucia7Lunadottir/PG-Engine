"""Окно Timeline — на C# (engine/src/PG.Editor/Timeline), как Timeline в Unity (её 14.12: «нет кнопок создания клипа, нет
контекстного меню, нет видимости Blend… не выглядит как Unity Timeline», «планировали уйти в C# полностью»).
Здесь — окно в редакторе: тот же файл, мышь, «Свойства» клипа, отмена, проигрывание, Director. Правки и рисование
проверяют тесты на C#: engine/tests/PG.Editor.Tests/TimelineDocumentTests.cs и TimelineStripTests.cs."""
import json

from PyQt6.QtWidgets import QApplication

from pg_editor.core import component_ops, presets
from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401

VIEW = "builtin:timeline"
RULER, ROW, NAMES = 28, 34, 290         # размеры ленты: StripLayout.cs


def settled(view):
    """Окно разложилось под свой нынешний размер: что-то нарисовано во всю его ширину. Размер доходит до окна не сразу."""
    wait(lambda: any(draw.get("box") and abs(draw["box"][2] - view.width()) < 2 for draw in view.picture.draws), 30000)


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
    texts = lambda: [draw["text"] for draw in view.picture.draws if draw.get("text")]       # noqa: E731
    wait(lambda: "Hero.glb#Run" in texts() and "Pony" in texts() and "Музыка" in texts(), 30000)
    settled(view)
    pause(400)
    if os.environ.get("PG_SHOT"):
        dock.grab().save(os.environ["PG_SHOT"])
    assert "Cut" in texts()                                       # имя файла на полоске
    # «＋» в шапке второй дорожки (Override): клип встаёт на бегунок, в начало
    bar = min(draw["box"][1] for draw in view.picture.draws if draw.get("text") == "1")      # верх ленты: отметка «1» линейки (ноль есть и в поле времени)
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
    assert sorted(clip["start"] for clip in clips()) == [0, 3]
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
    clock = lambda: next((float(text.replace(",", ".")) for text in texts() if text.replace(",", ".").replace(".", "").isdigit() and "." in text.replace(",", ".")), 0.0)   # noqa: E731
    view.said.emit({"type": "key", "key": "Space"})
    wait(lambda: view.always, 20000)
    wait(lambda: clock() > 0.2, 20000)
    view.said.emit({"type": "key", "key": "Space"})
    wait(lambda: not view.always, 20000)
    # клип Tween (дорожка «Полёт»): галочка «Конец — ручками в „Сцене“» отдаёт ручки сцены концу клипа
    tween_at = (NAMES + 5.0 * 80, bar - 2 + RULER + ROW * 3 + ROW / 2)
    view.said.emit({"type": "mouse", "x": tween_at[0], "y": tween_at[1], "held": True})
    view.said.emit({"type": "mouse", "x": tween_at[0], "y": tween_at[1], "held": False})
    label = lambda: next((draw["box"] for draw in view.picture.draws if draw.get("text", "").startswith("Конец — ручками")), None)     # noqa: E731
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
    texts = lambda: [draw["text"] for draw in view.picture.draws if draw.get("text")]       # noqa: E731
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


@built
def test_timeline_end_is_based_on_clips_or_a_fixed_length(game, tmp_path):     # noqa: F811
    """Её 15.12: «Timeline не имеет настройки конца, как Based On Clips и Duration». Справа, когда ничего не выбрано:
    Duration Mode и Duration. По клипам — кончается с последним клипом; заданная длина — столько, сколько написано."""
    import os
    win = game
    wait(lambda: VIEW in win.extensions.windows.docks, 30000)
    box = presets.create(win.doc, "cube")
    path = tmp_path / "End.pgtimeline"
    path.write_text(json.dumps({"format": 1, "length": 10, "tracks": [{"id": "t", "type": "Tween", "name": "Tween", "target": box, "clips": [{"start": 0, "length": 2}]}]}))
    win.links.timelines.open(str(path))
    dock = win.extensions.windows.docks[VIEW]
    dock.setFloating(True)
    dock.resize(1340, 420)
    dock.show()
    view = win.extensions.windows.views[VIEW]
    texts = lambda: [draw["text"] for draw in view.picture.draws if draw.get("text")]       # noqa: E731
    length = lambda: json.loads(path.read_text())["length"]                         # noqa: E731

    def click(text, dx=0):
        clip_box = max((draw["box"] for draw in view.picture.draws if draw.get("text") == text), key=lambda box: box[0])      # самое правое: форма, а не линейка
        at = (clip_box[0] + clip_box[2] / 2 + dx, clip_box[1] + clip_box[3] / 2)
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})      # мышь сначала наводится, потом нажимает
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True})
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})
    wait(lambda: {"Duration Mode", "Duration", "Fixed Length"} <= set(texts()), 30000)      # старый файл с длиной 10 — заданная длина
    settled(view)
    assert "10" in texts()
    pause(300)
    if os.environ.get("PG_SHOT"):
        dock.grab().save(os.environ["PG_SHOT"])
    click("Fixed Length")                                         # раскрыть список режимов
    wait(lambda: "Based On Clips" in texts(), 20000)
    click("Based On Clips")
    wait(lambda: length() == 0, 20000)                            # по клипам: в файле длина 0, игра считает конец сама
    wait(lambda: "Based On Clips" in texts() and "Fixed Length" not in texts(), 20000)
    assert "2" in texts()                                         # Duration показывает конец последнего клипа
    view.said.emit({"type": "mouse", "x": 600, "y": 200, "held": False})
    view.said.emit({"type": "key", "key": "z", "ctrl": True})     # Ctrl+Z — у Timeline своя отмена
    wait(lambda: length() == 10 and "Fixed Length" in texts(), 20000)
    pause(300)
    click("10")                                                   # поле Duration: напечатать новую длину
    wait(lambda: view.keys.typing, 20000)
    for key in ("Backspace", "Backspace"):
        view.said.emit({"type": "key", "key": key})
    for letter in "4.5":
        view.said.emit({"type": "text", "text": letter})
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: length() == 4.5, 20000)
    # выбрала клип — справа его поля, настроек Timeline не видно; кнопка «⚙ Timeline» возвращает их
    clip = min((draw["box"] for draw in view.picture.draws if draw.get("text") == "Tween" and draw["box"][0] > 290), key=lambda box: box[0])
    at = (clip[0] + clip[2] / 2, clip[1] + 6)
    for held in (False, True, False):
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": held})
    wait(lambda: "Ease" in texts() and "Duration Mode" not in texts(), 20000)
    click("⚙ Timeline")
    wait(lambda: "Duration Mode" in texts() and "Ease" not in texts(), 20000)
    assert not errors(win), errors(win)
