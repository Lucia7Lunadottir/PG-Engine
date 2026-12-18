"""«Свойства» на новом интерфейсе (PG.Editor/Inspector): вкладка рядом со старыми, те же данные, та же отмена."""
from pathlib import Path

import pytest
from PyQt6.QtCore import QMimeData, QPointF, Qt
from PyQt6.QtGui import QDropEvent, QGuiApplication, QVector3D

from pg_editor.core.assets import asset_meta
from pg_editor.core import component_ops, presets, ui_presets
from pg_editor.core.mime import ENTITY
from pg_editor.panels.extensions.view import ExtensionView
from test_assets import blender, painted_glb               # noqa: F401
from test_engine import built, wait
from test_extensions import click
from test_play import errors, game, pause                        # noqa: F401

VIEW = "builtin:inspector"


@pytest.fixture(autouse=True)
def drawn(win):
    """Здесь проверяется сам C#-инспектор щелчками по картинке; настоящие виджеты — test_inspector_widgets.py."""
    win.extensions.windows.widgets = False


def settled(win):
    """Окно разложилось под свой нынешний размер (он доходит до окна не сразу): что-то нарисовано во всю ширину."""
    view = win.extensions.windows.views[VIEW]
    wait(lambda: any(draw.get("box") and abs(draw["box"][2] - view.width()) < 2 for draw in view.picture.draws), 30000)


def texts(win):
    view = win.extensions.windows.views.get(VIEW)
    return [draw.get("text") for draw in view.picture.draws if draw.get("text")] if view else []


def where(win, text):
    view = win.extensions.windows.views[VIEW]
    return next(draw["box"] for draw in view.picture.draws if draw.get("text") == text)


@built
def test_new_inspector_shows_and_edits_the_selection(game):     # noqa: F811
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)                                       # размер не зависит от соседних вкладок
    dock.resize(420, 820)
    dock.show()
    settled(win)
    dock.raise_()
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: "Intensity" in texts(win), 20000)
    assert "▾ Light" in texts(win) and "▾ Transform" in texts(win)
    win.doc.patch("x", "scene", lamp, ["components", "Light", "Intensity"], 7.0)        # поменяли в старых «Свойствах»
    wait(lambda: "7" in texts(win), 20000)
    shadows = lambda: win.doc.data["scene"][lamp]["components"]["Light"]["CastShadows"]     # noqa: E731
    before, count = shadows(), win.doc.undo.count()
    x, y, width, height = where(win, "Cast Shadows")
    pause(300)
    click(win.extensions.windows.views[VIEW], x + 130, y + height / 2)
    wait(lambda: shadows() != before, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert shadows() == before
    assert not errors(win), errors(win)
    assert isinstance(win.extensions.windows.views[VIEW], ExtensionView)


@built
def test_long_inspector_scrolls(game):                           # noqa: F811
    """Окно ниже содержимого: колесо прокручивает, нижние поля становятся видны."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(420, 220)
    dock.show()
    settled(win)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: "▾ Light" in texts(win), 20000)
    view = win.extensions.windows.views[VIEW]
    wait(lambda: "Cast Shadows" in texts(win), 20000)
    assert where(win, "Cast Shadows")[1] > view.height()          # ниже края окна
    for _ in range(6):
        view.said.emit({"type": "wheel", "x": 100.0, "y": 100.0, "notches": -3.0})
    wait(lambda: where(win, "Cast Shadows")[1] < view.height() - 10, 20000)     # прокрутили — видно


def near(win, text, y):
    """Тот из одинаковых текстов (⋮ у каждой карточки), что ближе всех к строке y."""
    view = win.extensions.windows.views[VIEW]
    return min((draw["box"] for draw in view.picture.draws if draw.get("text") == text), key=lambda box: abs(box[1] - y))


def press(win, box):
    x, y, width, height = box
    click(win.extensions.windows.views[VIEW], x + width / 2, y + height / 2)


@built
def test_card_menu_and_add_component(game):                      # noqa: F811
    """⋮ → «Убрать» снимает компонент, галочка выключает, «Добавить компонент» по группам добавляет — всё с отменой."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(420, 900)
    dock.show()
    settled(win)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    item = lambda: win.doc.data["scene"][lamp]                    # noqa: E731
    wait(lambda: "▾ Light" in texts(win), 20000)
    pause(300)
    light_y = where(win, "▾ Light")[1]
    x, y, width, height = near(win, "⋮", light_y)
    click(win.extensions.windows.views[VIEW], x - 20, y + height / 2)    # галочка слева от ⋮
    wait(lambda: "Light" in item().get("off", ()), 20000)
    press(win, near(win, "⋮", light_y))
    wait(lambda: "Убрать компонент" in texts(win), 20000)
    press(win, where(win, "Убрать компонент"))
    wait(lambda: "Light" not in item()["components"], 20000)
    wait(lambda: "▾ Light" not in texts(win), 20000)
    wait(lambda: not win.extensions.busy)
    win.doc.undo.undo()
    assert "Light" in item()["components"]
    wait(lambda: "▾ Light" in texts(win), 20000)
    press(win, where(win, "＋ Добавить компонент"))
    wait(lambda: "Физика" in texts(win), 20000)
    assert "Light" not in texts(win)                             # что уже есть — не предлагают
    view = win.extensions.windows.views[VIEW]
    group = next(draw for draw in view.picture.draws if draw.get("text") == "Физика")
    assert group["clip"][3] <= 320 and group["clip"][1] + group["clip"][3] < view.height()   # своя прокрутка, не за краем окна
    press(win, where(win, "Поиск"))
    view.said.emit({"type": "text", "text": "rigid"})
    wait(lambda: "Rigid Body" in texts(win) and "Физика" in texts(win) and "Графика" not in texts(win), 20000)
    pause(300)
    press(win, where(win, "Rigid Body"))
    wait(lambda: "RigidBody" in item()["components"], 20000)
    wait(lambda: "▾ Rigid Body" in texts(win), 20000)
    assert not errors(win), errors(win)


@built
def test_list_fields_open_as_dropdowns(game):                    # noqa: F811
    """Группа микшера — раскрывающийся список из редактора; выбор — одна отмена. ▶ у звука просит редактор послушать (без звука в тесте)."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(420, 900)
    dock.show()
    settled(win)
    heard = []
    win.sound.listen = lambda path, start=0.0: heard.append(path)
    sound = presets.create(win.doc, "sound")
    win.doc.patch("x", "scene", sound, ["components", "AudioSource", "Clip"], "a.wav")
    (Path(win.workspace.project) / "a.wav").write_bytes(b"RIFF")
    win.doc.select("scene", [sound])
    group = lambda: win.doc.data["scene"][sound]["components"]["AudioSource"]["Group"]    # noqa: E731
    wait(lambda: "Effects" in texts(win), 20000)
    pause(300)
    count = win.doc.undo.count()
    press(win, where(win, "Effects"))
    wait(lambda: texts(win).count("Voice") == 1 and "Music" in texts(win), 20000)       # строки списка поверх окна
    press(win, where(win, "Voice"))
    wait(lambda: group() == "Voice", 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    wait(lambda: "Music" not in texts(win), 20000)                                         # закрылся
    press(win, where(win, "▶"))
    wait(lambda: heard, 20000)
    assert heard[0].endswith("a.wav")
    win.doc.undo.undo()
    assert group() == "Effects"
    assert not errors(win), errors(win)


@built
def test_event_field_like_unity_event(game):                     # noqa: F811
    """Событие: «＋ Добавить вызов» → объект этот же, метод из списка, значение по методу; ✕ убирает. Каждое — одна отмена."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1000)
    dock.show()
    settled(win)
    thing = presets.create(win.doc, "empty")
    win.doc.edit("x", "scene", {thing: {**win.doc.data["scene"][thing], "components": {**win.doc.data["scene"][thing]["components"], "Button": {"OnClick": []}}}})
    win.doc.select("scene", [thing])
    calls = lambda: win.doc.data["scene"][thing]["components"]["Button"]["OnClick"]      # noqa: E731
    wait(lambda: "＋ Что вызвать" in texts(win), 20000)
    pause(300)
    count = win.doc.undo.count()
    press(win, where(win, "＋ Что вызвать"))
    wait(lambda: len(calls()) == 1, 20000)
    assert calls()[0]["object"] == thing and calls()[0]["call"] == ""
    wait(lambda: "Ничего" in texts(win), 20000)
    pause(300)
    press(win, where(win, "Ничего"))
    wait(lambda: "Object.LoadScene" in texts(win), 20000)
    press(win, where(win, "Object.LoadScene"))
    wait(lambda: calls()[0]["call"] == "Object.LoadScene" and calls()[0]["value"] == "", 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 2
    pause(300)
    press(win, where(win, "✕"))
    wait(lambda: calls() == [], 20000)
    wait(lambda: not win.extensions.busy)
    win.doc.undo.undo()
    assert calls()[0]["call"] == "Object.LoadScene"
    assert not errors(win), errors(win)



def drag(view, start, end, step_ms=0):
    """Нажать в одной точке, протянуть, отпустить в другой. step_ms — пауза между движениями, как рукой."""
    view.said.emit({"type": "mouse", "x": start[0], "y": start[1], "held": False})
    view.said.emit({"type": "mouse", "x": start[0], "y": start[1], "held": True})
    for index in range(1, 5):
        if step_ms:
            pause(step_ms)
        view.said.emit({"type": "mouse", "x": start[0] + (end[0] - start[0]) * index / 4, "y": start[1] + (end[1] - start[1]) * index / 4, "held": True})
    view.said.emit({"type": "mouse", "x": end[0], "y": end[1], "held": False})


@built
def test_curve_and_gradient_points_are_dragged(game):          # noqa: F811
    """Кривая и градиент частиц: щелчок по полоске ставит точку, перетаскивание двигает её — одна отмена на движение."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 2600)
    dock.show()
    settled(win)
    sparks = presets.create(win.doc, "particles")
    win.doc.select("scene", [sparks])
    part = lambda: win.doc.data["scene"][sparks]["components"]["ParticleSystem"]       # noqa: E731
    wait(lambda: "Size Over Life" in texts(win), 20000)
    pause(300)
    view = win.extensions.windows.views[VIEW]

    def strip_below(label):
        """Полоска под подписью — когда окно уже разложилось: два раза подряд на одном месте."""
        def now():
            y = where(win, label)[1]
            return min((draw["box"] for draw in view.picture.draws if not draw.get("text") and abs(draw["box"][3] - 56) < 3 and draw["box"][1] > y), key=lambda box: box[1])
        seen = [None]

        def settled():
            box, seen[0] = now(), seen[0]
            same, seen[0] = box == seen[0], box
            pause(200)
            return same
        wait(settled, 20000)
        return seen[0]

    before, count = len(part()["SizeOverLife"]), win.doc.undo.count()
    x, y, width, height = strip_below("Size Over Life")
    drag(view, (x + width * .5, y + height * .5), (x + width * .6, y + height * .2))
    wait(lambda: len(part()["SizeOverLife"]) == before + 1, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1                     # всё движение — одна правка
    added = min(part()["SizeOverLife"], key=lambda key_frame: abs(key_frame[0] - .6))
    assert abs(added[0] - .6) < .05 and added[1] > .7            # протянули вправо и вверх: начали с середины высоты
    colors = len(part()["Colors"])
    x, y, width, height = strip_below("Colors")
    click(view, x + width * .3, y + height / 2)
    wait(lambda: len(part()["Colors"]) == colors + 1, 20000)
    wait(lambda: not win.extensions.busy)
    win.doc.undo.undo()
    assert len(part()["Colors"]) == colors
    assert not errors(win), errors(win)


@blender
@built
def test_material_slots_follow_the_model(game, painted_glb):    # noqa: F811
    """Слоты материалов модели: видно, что стоит из модели; выбрали другой — записан только он; «Из модели» — убран."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(520, 1400)
    dock.show()
    settled(win)
    win.assets.drop(str(painted_glb), QVector3D(0, 0, 0), QPointF())
    pony = win.doc.selection["scene"][0]
    (Path(win.workspace.project) / "Gold.pgmat").write_text('{"Color": "#ffcc00"}')
    body = "Materials/Pony/Body.pgmat  (из модели)"
    win.doc.select("scene", [])
    win.doc.select("scene", [pony])
    wait(lambda: body in texts(win), 30000)
    pause(300)
    press(win, where(win, body))
    wait(lambda: "Gold.pgmat" in texts(win), 20000)
    press(win, where(win, "Gold.pgmat"))
    own = lambda: win.doc.data["scene"][pony]["components"]["MeshRenderer"]["Materials"]    # noqa: E731
    wait(lambda: own() == {"#0": "Gold.pgmat"}, 20000)                 # слот — номер материала в модели, не имя
    wait(lambda: not win.extensions.busy)
    pause(300)
    press(win, where(win, "Gold.pgmat"))
    wait(lambda: "Из модели" in texts(win), 20000)
    press(win, where(win, "Из модели"))
    wait(lambda: own() == {}, 20000)
    assert not errors(win), errors(win)


@built
def test_dragging_a_slider_is_one_undo(game):                    # noqa: F811
    """Тянут ползунок через много значений — одна отмена; новое движение после паузы — уже вторая."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 900)
    dock.show()
    settled(win)
    door = presets.create(win.doc, "cube")
    component_ops.add(win.doc, [door], "Door")
    win.doc.select("scene", [door])
    angle = lambda: win.doc.data["scene"][door]["components"]["Door"]["OpenAngle"]       # noqa: E731
    wait(lambda: "Open Angle" in texts(win), 20000)
    pause(300)
    view = win.extensions.windows.views[VIEW]
    x, y, width, height = where(win, "Open Angle")
    start, count, before = angle(), win.doc.undo.count(), angle()
    tx, ty, tw, th = next(draw["box"] for draw in view.picture.draws if not draw.get("text") and abs(draw["box"][3] - 6) < 1 and abs(draw["box"][1] + 3 - y - height / 2) < 8)
    track = (tx + tw - 3, ty + th / 2)                           # правый край полоски (справа от неё — число)
    drag(view, (tx + tw * .4, track[1]), track, step_ms=150)     # через несколько значений, как рукой
    wait(lambda: angle() != before, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    pause(1000)                                                  # пауза: следующее движение — своя отмена
    drag(view, track, (tx + tw * .3, track[1]), step_ms=150)
    wait(lambda: not win.extensions.busy)
    wait(lambda: win.doc.undo.count() == count + 2, 20000)
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert angle() == start
    assert not errors(win), errors(win)


@built
def test_rect_transform_card_like_unity(game):                  # noqa: F811
    """RectTransform: четыре числа зависят от якорей; Width пишет размер одной правкой; клетка «Stretch» растягивает, не сдвигая."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1100)
    dock.show()
    settled(win)
    image = ui_presets.create(win.doc, "ui_image")
    rect = lambda: win.doc.data["scene"][image]["components"]["RectTransform"]      # noqa: E731
    wait(lambda: "Pos X" in texts(win) and "Width" in texts(win), 20000)
    assert "Size" not in texts(win)                              # место и размер показывают четыре числа
    pause(300)
    view = win.extensions.windows.views[VIEW]
    count = win.doc.undo.count()
    x, y, width, height = where(win, "Width")
    fx, fy, fw, fh = min((draw["box"] for draw in view.picture.draws if not draw.get("text") and abs(draw["box"][3] - 27) < 2
                          and abs(draw["box"][1] + 13 - y - height) < 8 and draw["box"][0] > x), key=lambda box: box[0])
    click(view, fx + fw / 2, fy + fh / 2)                        # поле справа от подписи
    for key in ("End",) + ("Backspace",) * 6:
        view.said.emit({"type": "key", "key": key})
    view.said.emit({"type": "text", "text": "250"})
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: rect()["Size"][0] == 250, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    box = lambda: win.doc.data["scene"][image]["components"]["RectTransform"]["Position"]   # noqa: E731
    before = box()
    pause(300)
    anchors = min((draw["box"] for draw in view.picture.draws if not draw.get("text") and 40 < draw["box"][2] < 60 and abs(draw["box"][3] - 56) < 2), key=lambda box: box[1])
    press(win, anchors)
    pause(400)
    cells = sorted({tuple(draw["box"]) for draw in view.picture.draws if not draw.get("text") and abs(draw["box"][2] - 40) < 2 and abs(draw["box"][3] - 40) < 2}, key=lambda box: (box[1], box[0]))
    assert len(cells) == 16
    press(win, cells[-1])                                        # Stretch · Stretch
    wait(lambda: rect()["AnchorMin"] == [0.0, 0.0] and rect()["AnchorMax"] == [1.0, 1.0], 20000)
    wait(lambda: "Left" in texts(win) and "Bottom" in texts(win), 20000)
    assert not errors(win), errors(win)


@built
def test_material_is_edited_right_on_the_object(game):          # noqa: F811
    """Материал объекта — прямо в его «Свойствах»: правка меняет сам материал, Ctrl+Z возвращает; испорченный файл не ломает окно."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1600)
    dock.show()
    settled(win)
    (Path(win.workspace.project) / "Red.pgmat").write_text('{"Color": "#ff0000", "Roughness": 0.5}')
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    win.doc.select("scene", [cube])
    wait(lambda: "▾ Материал «Red»" in texts(win) and "Roughness" in texts(win), 20000)
    pause(300)
    view = win.extensions.windows.views[VIEW]
    x, y, width, height = where(win, "Roughness")
    fx, fy, fw, fh = max((draw["box"] for draw in view.picture.draws if not draw.get("text") and abs(draw["box"][3] - 27) < 2
                          and abs(draw["box"][1] + 13 - y - height) < 8 and draw["box"][0] > x), key=lambda box: box[0])
    click(view, fx + fw / 2, fy + fh / 2)
    for key in ("End",) + ("Backspace",) * 6:
        view.said.emit({"type": "key", "key": key})
    view.said.emit({"type": "text", "text": "0.1"})
    rough = lambda: win.doc.data["materials"]["Red.pgmat"]["Roughness"]          # noqa: E731
    wait(lambda: rough() == .1, 20000)
    wait(lambda: not win.extensions.busy)
    win.doc.undo.undo()
    assert rough() == .5                                         # напечатанное «0.1» — одна отмена
    (Path(win.workspace.project) / "Bad.pgmat").write_text("junk")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Bad.pgmat")
    wait(lambda: "▾ Материал «Red»" not in texts(win), 20000)
    assert not errors(win), errors(win)


@built
def test_copy_and_paste_component_values(game):                 # noqa: F811
    """⋮ → «Копировать» у одной лампы, «Вставить» у другой: значения перенеслись одной отменой."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1000)
    dock.show()
    settled(win)
    one, two = presets.create(win.doc, "lamp"), presets.create(win.doc, "lamp")
    win.doc.patch("x", "scene", one, ["components", "Light", "Intensity"], 9.0)
    power = lambda entity_id: win.doc.data["scene"][entity_id]["components"]["Light"]["Intensity"]       # noqa: E731

    def menu_action(text):
        wait(lambda: "▾ Light" in texts(win), 20000)
        pause(300)
        press(win, near(win, "⋮", where(win, "▾ Light")[1]))
        wait(lambda: text in texts(win), 20000)
        press(win, where(win, text))
    win.doc.select("scene", [one])
    menu_action("Скопировать значения")
    wait(lambda: '"Intensity"' in QGuiApplication.clipboard().text(), 20000)
    wait(lambda: not win.extensions.busy)
    win.doc.select("scene", [two])
    wait(lambda: "Скопировать значения" not in texts(win), 20000)          # другой объект — карточки заново, меню закрыто
    count = win.doc.undo.count()
    menu_action("Вставить значения")
    wait(lambda: power(two) == 9.0, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    assert not errors(win), errors(win)


@built
def test_terrain_card_like_unity(game):                          # noqa: F811
    """Terrain: вкладки берут инструмент сцены, «Рисование» → краска показывает палитру, слой добавляется одной отменой, «Настройки» — обычные поля."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(480, 1400)
    dock.show()
    settled(win)
    tools = []
    win.inspector.tool_wanted.disconnect()
    win.inspector.tool_wanted.connect(lambda name, values: tools.append((name, dict(values))))
    ground = presets.create(win.doc, "terrain")
    win.doc.select("scene", [ground])
    values = lambda: win.doc.data["scene"][ground]["components"]["Terrain"]          # noqa: E731
    wait(lambda: "Рисование" in texts(win) and "Лес" in texts(win) and "Настройки" in texts(win), 20000)
    pause(300)
    press(win, where(win, "Рисование"))
    wait(lambda: tools and tools[-1][0] == "terrain", 20000)
    press(win, where(win, "Поднять или опустить"))
    wait(lambda: "Краска (слои)" in texts(win), 20000)
    press(win, where(win, "Краска (слои)"))
    wait(lambda: "Слой 1" in texts(win) and tools[-1][1]["Brush"] == "Paint", 20000)
    pause(300)
    count, layers = win.doc.undo.count(), values().get("LayerCount", 4)
    press(win, where(win, "Добавить слой"))
    wait(lambda: values().get("LayerCount", 4) == layers + 1, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    wait(lambda: f"Слой {layers + 1}" in texts(win), 20000)
    pause(300)
    press(win, where(win, f"Слой {layers + 1}"))
    wait(lambda: tools[-1][1]["Layer"] == layers + 1, 20000)
    assert "Повтор, м" in texts(win)                             # поля выбранного слоя
    press(win, where(win, "Настройки"))
    wait(lambda: "Resolution" in texts(win) and "Импорт карты высот…" in texts(win), 20000)
    assert not errors(win), errors(win)


def type_into(win, label, text, last=False):
    """Щёлкнуть в поле справа от подписи и вписать text (старое стирается). last — самое правое: у поля с ползунком число справа."""
    view = win.extensions.windows.views[VIEW]
    x, y, width, height = where(win, label)
    fx, fy, fw, fh = (max if last else min)((draw["box"] for draw in view.picture.draws if not draw.get("text") and abs(draw["box"][3] - 27) < 2
                          and abs(draw["box"][1] + 13 - y - height) < 8 and draw["box"][0] > x), key=lambda box: box[0])
    click(view, fx + fw / 2, fy + fh / 2)
    for key in ("End",) + ("Backspace",) * 12:
        view.said.emit({"type": "key", "key": key})
    view.said.emit({"type": "text", "text": text})
    view.said.emit({"type": "key", "key": "Enter"})


@built
def test_several_selected_like_unity(game):                     # noqa: F811
    """Две лампы: разная сила — «—»; вписали число — у обеих, одной отменой. Общие компоненты — только они."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1000)
    dock.show()
    settled(win)
    one, two, box = presets.create(win.doc, "lamp"), presets.create(win.doc, "lamp"), presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", one, ["components", "Light", "Intensity"], 2.0)
    win.doc.patch("x", "scene", two, ["components", "Light", "Intensity"], 7.0)
    power = lambda entity_id: win.doc.data["scene"][entity_id]["components"]["Light"]["Intensity"]       # noqa: E731
    win.doc.select("scene", [one, two])
    wait(lambda: "▾ Light" in texts(win) and "—" in texts(win), 20000)
    pause(300)
    count = win.doc.undo.count()
    type_into(win, "Intensity", "3")
    wait(lambda: power(one) == power(two) == 3, 20000)
    wait(lambda: not win.extensions.busy)
    assert win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert (power(one), power(two)) == (2.0, 7.0)
    win.doc.patch("x", "scene", one, ["components", "Transform", "Position"], [1.0, 2.0, 3.0])
    win.doc.patch("x", "scene", two, ["components", "Transform", "Position"], [4.0, 5.0, 6.0])
    place = lambda entity_id: win.doc.data["scene"][entity_id]["components"]["Transform"]["Position"]      # noqa: E731
    pause(300)
    type_into(win, "Position", "9")                              # первое поле справа — X
    wait(lambda: place(one)[0] == place(two)[0] == 9, 20000)
    assert place(one)[1:] == [2.0, 3.0] and place(two)[1:] == [5.0, 6.0]          # Y и Z у каждого свои
    win.doc.select("scene", [one, box])
    wait(lambda: "▾ Transform" in texts(win) and "▾ Light" not in texts(win), 20000)       # Light есть не у всех
    assert not errors(win), errors(win)


def field_right_of(win, label):
    view = win.extensions.windows.views[VIEW]
    x, y, width, height = where(win, label)
    return min((draw["box"] for draw in view.picture.draws if not draw.get("text") and abs(draw["box"][3] - 27) < 2
                and abs(draw["box"][1] + 13 - y - height) < 8 and draw["box"][0] > x), key=lambda box: box[0])


@built
def test_drop_object_and_file_into_fields(game):               # noqa: F811
    """Объект из иерархии бросили в поле-ссылку, файл материала — в поле файла."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1100)
    dock.show()
    settled(win)
    lamp, cube = presets.create(win.doc, "empty"), presets.create(win.doc, "cube")
    component_ops.add(win.doc, [lamp], "AimIK")
    win.doc.select("scene", [lamp])
    wait(lambda: "Target" in texts(win), 20000)
    pause(300)
    view = win.extensions.windows.views[VIEW]
    fx, fy, fw, fh = field_right_of(win, "Target")
    mime = QMimeData()
    mime.setData(ENTITY, cube.encode())
    drop = QDropEvent(QPointF(fx + fw / 2, fy + fh / 2), Qt.DropAction.CopyAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    view.dropEvent(drop)                                         # то же, что отпустить мышь над полем
    wait(lambda: win.doc.data["scene"][lamp]["components"]["AimIK"]["Target"] == cube, 20000)
    (Path(win.workspace.project) / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    win.doc.select("scene", [cube])
    wait(lambda: "Material" in texts(win), 20000)
    pause(300)
    fx, fy, fw, fh = field_right_of(win, "Material")
    view.said.emit({"type": "drop", "x": fx + fw / 2, "y": fy + fh / 2, "entities": [], "files": [str(Path(win.workspace.project) / "Red.pgmat")]})
    wait(lambda: win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"] == "Red.pgmat", 20000)
    view.said.emit({"type": "drop", "x": fx + fw / 2, "y": fy + fh / 2, "entities": [], "files": ["/etc/hostname"]})   # чужой файл не берётся
    pause(500)
    assert win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"] == "Red.pgmat"
    assert not errors(win), errors(win)


@built
def test_files_from_the_project_are_shown_too(game):           # noqa: F811
    """Как старые «Свойства»: материал из «Проекта» — его поля (правка — в сам материал), скрипт — код и «Открыть», звук — волна и ▶."""
    from test_sound import make_wave
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1300)
    dock.show()
    settled(win)
    home = Path(win.workspace.project)
    (home / "Red.pgmat").write_text('{"Color": "#ff0000", "Roughness": 0.5}')
    win.assets.open_settings(home / "Red.pgmat")
    wait(lambda: "Red.pgmat" in texts(win) and "Roughness" in texts(win), 20000)
    pause(300)
    type_into(win, "Roughness", "0.25", last=True)
    wait(lambda: win.doc.data["materials"]["Red.pgmat"]["Roughness"] == .25, 20000)
    wait(lambda: not win.extensions.busy)
    (home / "Mover.cs").write_text("public class Mover\\n{\\n    public float Speed = 3;\\n}\\n")
    opened = []
    win.inspector.script_wanted.disconnect()
    win.inspector.script_wanted.connect(opened.append)
    win.inspector.show_script(str(home / "Mover.cs"))
    wait(lambda: "Mover.cs" in texts(win) and any("public float Speed" in x for x in texts(win)), 20000)
    pause(300)
    press(win, where(win, "Открыть код компонента"))
    wait(lambda: opened == [str(home / "Mover.cs")], 20000)
    heard = []                                                   # без настоящего звука на столе
    win.sound.link.look = lambda path: win.sound.link.looked.emit({"look": str(path), "length": 2.0, "rate": 24000, "channels": 1, "peaks": [.5] * 50})
    win.sound.link.play = lambda path, start=0.0, loop=None: (heard.append((path, start, loop)), win.sound.link.at.emit(start))
    tone = make_wave(home / "Tone.wav")
    win.sound.show_file(str(tone))
    wait(lambda: "Tone.wav" in texts(win) and any("24 kHz" in x for x in texts(win)), 20000)
    pause(300)
    press(win, where(win, "▶"))
    wait(lambda: heard and heard[-1][1] == 0.0, 20000)
    wait(lambda: "■" in texts(win), 20000)                       # играет — кнопка «стоп»
    press(win, where(win, "Своя петля"))
    wait(lambda: asset_meta.read(tone).get("loop_end") == 2.0, 20000)
    assert not errors(win), errors(win)


@built
def test_lock_folder_and_prefab_like_the_old_inspector(game):   # noqa: F811
    """Замок держит показанное; у папки — только имя; у копии префаба — строка префаба, «Вернуть» откатывает правку."""
    from pg_editor.core import scene_ops
    from test_tools import place
    win = game
    win.told = []
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1000)
    dock.show()
    settled(win)
    root = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [root])
    win.workspace.create_prefab()
    color = lambda: win.doc.data["scene"][root]["components"]["MeshRenderer"]["Color"]       # noqa: E731
    first = color()
    win.doc.patch("x", "scene", root, ["components", "MeshRenderer", "Color"], "#010203")
    win.doc.select("scene", [root])
    wait(lambda: any(x.startswith("◆ ") and "изменён" in x for x in texts(win)), 20000)
    pause(300)
    press(win, where(win, "Вернуть как в префабе"))
    wait(lambda: color() == first, 20000)
    wait(lambda: not win.extensions.busy)
    press(win, where(win, "🔓"))                                # закрепить на кубе
    wait(lambda: win.inspector.locked is not None, 20000)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    pause(1000)
    assert "▾ Light" not in texts(win) and "▾ Mesh Renderer" in texts(win)
    press(win, where(win, "🔒"))
    wait(lambda: win.inspector.locked is None, 20000)
    win.doc.select("scene", [lamp])
    wait(lambda: "▾ Light" in texts(win), 20000)
    folder = scene_ops.create_folder(win.doc, "Папка")
    win.doc.select("scene", [folder])
    wait(lambda: "Папка" in texts(win) and "▾ Transform" not in texts(win), 20000)
    assert "Слой" not in texts(win) and "＋ Добавить компонент" not in texts(win)
    assert not errors(win), errors(win)


@built
def test_vfx_graph_values_in_the_card(game):                    # noqa: F811
    """Числа, что VFX Graph отдаёт объекту (узлы с именем), — раздел Values в карточке VisualEffect, как у старых «Свойств»."""
    from pg_editor.core import schema
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1400)
    dock.show()
    settled(win)
    schema.EFFECTS["Spark.pgvfx"] = (schema.Field("Power", "float", 1.0),)
    try:
        item = presets.create(win.doc, "vfx")
        win.doc.patch("x", "scene", item, ["components", "VisualEffect", "Graph"], "Spark.pgvfx")
        win.doc.select("scene", [item])
        wait(lambda: "▾ Values" in texts(win) and "Power" in texts(win), 20000)
        pause(300)
        type_into(win, "Power", "5")
        wait(lambda: win.doc.data["scene"][item]["components"]["VisualEffect"].get("Values", {}).get("Power") == 5, 20000)
    finally:
        schema.EFFECTS.pop("Spark.pgvfx", None)
    assert not errors(win), errors(win)


@blender
@built
def test_model_shows_what_is_inside(game, painted_glb):         # noqa: F811
    """Модель из «Проекта»: её настройки и что внутри — сетки, материалы (щелчок открывает материал)."""
    import shutil
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1400)
    dock.show()
    settled(win)
    home = Path(win.workspace.project)
    (home / "Models").mkdir(exist_ok=True)
    model = Path(shutil.copy(painted_glb, home / "Models/Pony.glb"))
    win.assets.open_settings(model)
    wait(lambda: "▾ Материалы · 2" in texts(win), 30000)
    assert any(x.startswith("▾ Сетки") for x in texts(win)) and "Body" in texts(win) and "Skin" in texts(win)
    assert not errors(win), errors(win)


@built
def test_key_over_field_and_ping_reference(game):               # noqa: F811
    """Как у старых «Свойств»: I над полем — ключ анимации с его значением; ◎ у ссылки — показать, на что она указывает."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1100)
    dock.show()
    settled(win)
    keys, pointed = [], []
    win.clips.key_field = lambda section, path, value: keys.append((section, path, value))
    win.inspector.point_at = lambda scope, key: pointed.append((scope, key))
    aim, cube = presets.create(win.doc, "empty"), presets.create(win.doc, "cube")
    component_ops.add(win.doc, [aim], "AimIK")
    win.doc.patch("x", "scene", aim, ["components", "AimIK", "Target"], cube)
    win.doc.patch("x", "scene", aim, ["components", "AimIK", "Limit"], 33.0)
    win.doc.select("scene", [aim])
    wait(lambda: "Limit" in texts(win) and "◎" in texts(win), 20000)
    pause(300)
    view = win.extensions.windows.views[VIEW]
    fx, fy, fw, fh = field_right_of(win, "Limit")
    view.said.emit({"type": "mouse", "x": fx + 10, "y": fy + fh / 2, "held": False})     # мышь над полем
    view.said.emit({"type": "text", "text": "ш"})               # та же клавиша I в русской раскладке
    wait(lambda: keys, 20000)
    assert keys[0][0] == "scene" and keys[0][1] == ("components", "AimIK", "Limit") and keys[0][2] == 33.0
    press(win, near(win, "◎", where(win, "Target")[1]))
    wait(lambda: pointed == [("scene", cube)], 20000)
    assert win.doc.selection["scene"] == [aim]                   # выделение не сменилось
    assert not errors(win), errors(win)


@built
def test_material_balls_in_new_inspector(game):                 # noqa: F811
    """Её 11.12: «новые свойства не показывают превью у материалов в MeshRenderer» — шарик у поля Material и в карточке
    материала; поправила цвет — шарик перерисован."""
    from PyQt6.QtGui import QColor, QImage
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1600)
    dock.show()
    settled(win)
    (Path(win.workspace.project) / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    win.doc.select("scene", [cube])
    view = win.extensions.windows.views[VIEW]

    def balls():
        return [draw["image"] for draw in view.picture.draws if "material-balls" in (draw.get("image") or "")]

    wait(lambda: len(balls()) >= 2, 20000)                       # у поля Material и большой в карточке «Материал «Red»»
    middle = QImage(balls()[0])
    red = QColor(middle.pixel(48, 60))
    assert red.red() > 150 and red.green() < 80
    win.doc.patch("x", "materials", "Red.pgmat", ["Color"], "#0000ff")      # как правка в карточке
    wait(lambda: balls() and all(QColor(QImage(ball).pixel(48, 60)).blue() > 150 for ball in balls()), 20000)
    assert not errors(win), errors(win)


def wide_picture(path):
    """Картинка 1024 × 512 с прозрачной половиной: для превью в «Свойствах»."""
    from PyQt6.QtGui import QColor, QImage
    image = QImage(1024, 512, QImage.Format.Format_ARGB32)
    image.fill(QColor(255, 0, 0, 255))
    for y in range(512):
        for x in range(512, 1024, 8):
            image.setPixelColor(x, y, QColor(0, 0, 0, 0))
    path.parent.mkdir(exist_ok=True)
    image.save(str(path))
    return path


@built
def test_texture_shows_its_preview(game):         # noqa: F811
    """Её 14.12: «у текстур нет превью» — в обоих «Свойствах» картинка и её размер; MaxSize меньше — видно, какой она будет в игре."""
    win = game
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1400)
    dock.show()
    settled(win)
    picture = wide_picture(Path(win.workspace.project) / "Textures/wide.png")
    win.assets.open_settings(picture)
    wait(lambda: any(x.startswith("1024 × 512") for x in texts(win)), 30000)
    win.doc.patch("x", "textures", "Textures/wide.png", ["MaxSize"], "256")
    wait(lambda: any(x.endswith("→ 256 × 128") for x in texts(win)), 30000)              # и в «Свойствах» на C#
    assert not errors(win), errors(win)
