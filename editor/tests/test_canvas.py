"""Интерфейс, как UGUI: элементы — обычные объекты сцены. Раскладывает движок."""
import pytest
from PyQt6.QtCore import QEvent, QPoint, QPointF, Qt
from PyQt6.QtGui import QColor
from PyQt6.QtTest import QTest

from canvas_hands import CanvasHands
from helpers import groups, run
from pg_editor.core import presets, rects, scene_ops, schema, ui_presets
from pg_editor.core.document import validate
from test_assets import png
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from test_ui import color, mouse

FULL = (0, 0, 1920, 1080)


def rect(win, i):
    return win.doc.data["scene"][i]["components"]["RectTransform"]


def part(win, i, component):
    return win.doc.data["scene"][i]["components"][component]


# --- якоря ---------------------------------------------------------------------------------
@pytest.mark.parametrize("x", rects.ACROSS)
@pytest.mark.parametrize("y", rects.DOWN)
def test_changing_anchors_keeps_place(x, y):
    r = {"AnchorMin": [.5, .5], "AnchorMax": [.5, .5], "Pivot": [.3, .8], "Position": [120.0, -40.0], "Size": [300.0, 80.0]}
    before = rects.box(r, FULL)
    new = rects.anchored(r, x, y, FULL)
    assert rects.box(new, FULL) == pytest.approx(before, abs=.01) and rects.names_of(new) == (x, y)
    assert rects.box(rects.placed(new, (10, 20, 30, 40), FULL), FULL) == pytest.approx((10, 20, 30, 40))
    snapped = rects.box(rects.anchored(r, x, y, FULL, snap=True), FULL)
    want = {"Left": 0, "Center": 810, "Right": 1620, "Stretch": 0}[x], {"Top": 0, "Center": 500, "Bottom": 1000, "Stretch": 0}[y]
    assert snapped[:2] == pytest.approx(want)


# --- создание ---------------------------------------------------------------------------------
@pytest.mark.parametrize("preset", ui_presets.ELEMENTS)
def test_every_element_is_created_with_canvas_and_undone_at_once(win, preset):
    before = len(win.doc.data["scene"])
    item = presets.create(win.doc, preset)
    scene = win.doc.data["scene"]
    assert rects.canvas_of(scene, item) and len(rects.canvases(scene)) == 1
    for entity in scene.values():
        for name, values in entity["components"].items():
            assert all(not (isinstance(v, str) and v.startswith("@")) for v in values.values()), name
            assert set(values) == {f.name for f in schema.COMPONENTS[name] if f.kind != "header"}
    win.doc.undo.undo()
    assert len(win.doc.data["scene"]) == before


def test_new_element_goes_into_selected_and_gets_free_name(win):
    panel = presets.create(win.doc, "ui_panel")
    a = presets.create(win.doc, "ui_button")
    win.doc.select("scene", [panel])
    b = presets.create(win.doc, "ui_button")
    scene = win.doc.data["scene"]
    assert scene[a]["parent"] == scene[b]["parent"] == panel and scene[b]["name"] == "Button 2"
    win.doc.select("scene", [next(i for i, e in scene.items() if e["name"] == "Pony")])
    assert scene[presets.create(win.doc, "ui_text")]["parent"] == rects.canvases(scene)[0]


def test_slider_knows_its_parts(win):
    s = presets.create(win.doc, "ui_slider")
    scene = win.doc.data["scene"]
    assert scene[part(win, s, "Slider")["Fill"]]["name"] == "Fill" and scene[part(win, s, "Slider")["Handle"]]["parent"] == s


def test_reparent_keeps_place_on_screen(win):
    a = presets.create(win.doc, "ui_empty")
    win.doc.patch("x", "scene", a, ["components", "RectTransform", "Position"], [200.0, 100.0])
    win.doc.select("scene", [])
    b = presets.create(win.doc, "ui_image")
    before = rects.box_of(win.doc.data["scene"], b)
    scene_ops.reparent(win.doc, [b], a)
    assert win.doc.data["scene"][b]["parent"] == a and rects.box_of(win.doc.data["scene"], b) == pytest.approx(before)


# --- «Свойства» ---------------------------------------------------------------------------------
def test_inspector_shows_rect_like_unity(win):
    """У элемента интерфейса вместо Transform — RectTransform; якоря меняются, не сдвигая элемент. Сама карточка — RectCard на C#."""
    i = presets.create(win.doc, "ui_image")
    titles = [g.title for g in groups(win)]
    assert "RectTransform" in titles and "Transform" not in titles
    run(win, "set_fields", id=i, component="RectTransform", values={"Size": [333, rect(win, i)["Size"][1]], "Position": [rect(win, i)["Position"][0], -50]})
    assert rect(win, i)["Size"][0] == 333 and rect(win, i)["Position"][1] == -50
    before = rects.box_of(win.doc.data["scene"], i)
    run(win, "anchor_rect", id=i, across="Stretch", down="Stretch", snap=False)
    assert rects.box_of(win.doc.data["scene"], i) == pytest.approx(before)        # якоря другие — элемент на месте
    run(win, "anchor_rect", id=i, across="Stretch", down="Stretch", snap=True)
    assert rects.box_of(win.doc.data["scene"], i) != pytest.approx(before)        # прилип к краям родителя


def test_rect_is_animated(win):
    from pg_editor.core.anim import anim_fields
    i = presets.create(win.doc, "ui_image")
    names = [n for n, _f in anim_fields.fields(win.doc, None, win.doc.data["scene"][i])]
    assert {"RectTransform.Position", "Image.FillAmount", "Image.Color"} <= set(names)


# --- старая вкладка -------------------------------------------------------------------------------
def test_old_canvas_becomes_objects():
    old = {"a": {"type": "ProgressBar", "name": "Health", "anchor_x": "Left", "anchor_y": "Bottom", "x": 8.0, "y": 25.0, "w": 280.0, "h": 28.0, "color": "#e0527d", "opacity": 1, "radius": 14, "value": .7, "order": 1},
           "b": {"type": "Button", "name": "Go", "anchor_x": "Right", "anchor_y": "Top", "x": 10, "y": 20, "w": 100, "h": 50, "text": "Да", "on_click": [{"object": "", "call": "", "value": None}], "order": 2},
           "c": {"type": "Panel", "name": "P", "anchor_x": "Stretch", "anchor_y": "Center", "x": 30, "y": 5, "w": 1, "h": 60, "order": 3}, "bad": {"type": "Nope"}}
    scene = validate({"format": 1, "scene": {}, "ui": old})["scene"]
    named = {e["name"]: i for i, e in scene.items()}
    where = lambda n: rects.box_of(scene, named[n])              # noqa: E731
    assert where("Health") == pytest.approx((8, 800 - 25 - 28, 280, 28)) and where("Go") == pytest.approx((1280 - 110, 20, 100, 50)) and where("P") == pytest.approx((30, 375, 1220, 60))
    assert scene[named["Health"]]["components"]["Image"]["FillAmount"] == .7 and scene[named["Text"]]["components"]["Text"]["Value"] == "Да"


# --- мышь --------------------------------------------------------------------------------------------
@pytest.fixture
def page(game):                                                  # noqa: F811
    game.resize(1600, 950)
    game.show()
    game.tabs.setCurrentWidget(game.ui_page)
    presets.create(game.doc, "canvas")
    settled(game.ui_page)
    return game.ui_page


def settled(page):
    """Холст разложен движком, и его окно (оно на C#) это показало."""
    win = page.window()
    pause(60)
    wait(lambda: not win.pages.canvas_link.busy and page.model.boxes)
    wait(lambda: not win.extensions.busy, 20000)
    pause(150)


def hands(page):
    """Руки у окна холста: одни на тест."""
    win = page.window()
    if not hasattr(win, "_canvas_hands"):
        win._canvas_hands = CanvasHands(win)
    return win._canvas_hands


def drag(page, a, b):
    hands(page).drag(a, b)
    settled(page)


def click(page, x, y):
    hands(page).click(at(page, x, y))
    settled(page)


def put(page, preset, x, y, w=200, h=100, parent=None):
    """Элемент в рамке холста."""
    doc = page.doc
    doc.select("scene", [parent or page.model.canvas])
    i = ui_presets.create(doc, preset)
    settled(page)
    page.model.put({i: (x, y, w, h)})
    settled(page)
    return i


def at(page, x, y):
    return hands(page).at(x, y)


@built
def test_drag_moves_with_children_and_one_undo(page):
    win = page.window()
    panel = put(page, "ui_image", 300, 300, 400, 300)
    child = put(page, "ui_button", 350, 350, 200, 80, parent=panel)
    win.doc.select("scene", [panel])
    before = dict(page.model.boxes)
    drag(page, at(page, 680, 580), at(page, 830, 650))
    settled(page)
    moved = page.model.boxes
    assert moved[panel][0] > before[panel][0] + 100 and moved[child][0] - moved[panel][0] == pytest.approx(before[child][0] - before[panel][0])
    assert rect(win, child) == {**rect(win, child)}
    win.doc.undo.undo()                                          # вся протяжка — одна отмена
    settled(page)
    assert page.model.boxes[panel] == pytest.approx(before[panel])


@built
def test_snaps_to_center_of_parent(page):
    i = put(page, "ui_image", 300, 300, 200, 100)
    reach = 4 / hands(page).zoom()
    drag(page, at(page, 400, 350), at(page, 400 + 560 - reach, 350 + 190 + reach))
    settled(page)
    assert page.model.boxes[i] == pytest.approx([860, 490, 200, 100], abs=.6)


@built
def test_resize_by_handles(page):
    i = put(page, "ui_image", 400, 300, 200, 100)
    drag(page, at(page, 600, 400), at(page, 700, 470))
    settled(page)
    x, y, w, h = page.model.boxes[i]
    assert (x, y) == pytest.approx((400, 300), abs=.5) and w > 260 and h > 140
    drag(page, at(page, 400, 300 + h / 2), at(page, 330, 300 + h / 2))
    settled(page)
    assert page.model.boxes[i][0] < 360 and page.model.boxes[i][0] + page.model.boxes[i][2] == pytest.approx(400 + w, abs=.6)


@built
def test_click_goes_through_empty_and_cycles_down(page):
    doc = page.doc
    below = put(page, "ui_image", 300, 300, 300, 300)
    empty = put(page, "ui_empty", 250, 250, 500, 500)
    top = put(page, "ui_image", 350, 350, 100, 100)
    doc.select("scene", [])
    settled(page)                                                # окно холста узнаёт о новом выделении не в тот же миг
    picked = []
    for _ in range(4):
        click(page, 400, 400)
        picked.append(doc.selection["scene"][0])
    assert picked == [top, below, empty, top]                    # щёлкаешь ещё — берётся тот, что ниже
    click(page, 700, 700)
    assert doc.selection["scene"] == [empty]
    click(page, 1500, 900)
    assert doc.selection["scene"] == []


@built
def test_band_select_align_and_nudge(page):
    doc = page.doc
    a, b = put(page, "ui_image", 300, 300, 100, 100), put(page, "ui_image", 600, 450, 200, 100)
    doc.select("scene", [])
    settled(page)
    drag(page, at(page, 250, 250), at(page, 900, 620))
    assert set(doc.selection["scene"]) == {a, b}
    page.model.align("top")
    settled(page)
    assert page.model.boxes[a][1] == page.model.boxes[b][1] == pytest.approx(300)
    doc.select("scene", [a])
    page.model.align("center_x")
    settled(page)
    assert page.model.boxes[a][0] == pytest.approx(910)
    view = hands(page).view
    hands(page).move(at(page, 960, 540), Qt.MouseButton.NoButton)        # клавиши идут окну, над которым мышь
    view.setFocus()
    QTest.keyClick(view, Qt.Key.Key_Right, Qt.KeyboardModifier.ShiftModifier)
    settled(page)
    assert page.model.boxes[a][0] == pytest.approx(920)
    view.setFocus()
    page.window().run(next(c for c in __import__("pg_editor.commands", fromlist=["EDIT"]).EDIT if c.key == "edit.duplicate"))
    assert len(doc.selection["scene"]) == 1 and doc.selection["scene"] != [a]


@built
def test_group_places_children_and_drag_reorders(page):
    doc = page.doc
    row = put(page, "ui_row", 300, 300, 800, 150)
    ids = [put(page, "ui_image", 0, 0, 100, 100, parent=row) for _ in range(3)]
    for i in ids:
        doc.patch("x", "scene", i, ["components", "RectTransform", "Size"], [100.0, 100.0])
    settled(page)
    assert [page.model.boxes[i][:2] for i in ids] == [[300, 300], [412, 300], [524, 300]] and set(ids) <= page.model.placed
    doc.select("scene", [ids[0]])
    drag(page, at(page, 350, 350), at(page, 610, 350))
    settled(page)
    order = [i for i, e in doc.ordered("scene") if e["parent"] == row]
    assert order == [ids[1], ids[2], ids[0]]


@built
def test_screen_change_and_second_canvas(page):
    i = put(page, "ui_image", 0, 0, 100, 100)
    page.doc.patch("x", "scene", i, ["components", "RectTransform"], rects.anchored(rect(page.window(), i), "Right", "Bottom", FULL, snap=True))
    page.set_screen(2400, 1080)
    settled(page)
    w, h = page.model.size
    assert page.model.boxes[i] == pytest.approx([w - 100, h - 100, 100, 100]) and w / h == pytest.approx(2400 / 1080)
    second = ui_presets.create(page.doc, "canvas")
    settled(page)
    assert page.model.canvas == second and len([k for k, _t in page.items() if k.startswith("canvas:")]) == 2
    page.doc.select("scene", [i])
    assert page.model.canvas != second


@built
def test_picture_dropped_becomes_image(page, tmp_path):
    png(tmp_path / "Textures/a.png", (255, 0, 0))
    page.window().pages.drop_picture(str(tmp_path / "Textures/a.png"), 500, 400)
    settled(page)
    i = page.doc.selection["scene"][0]
    assert part(page.window(), i, "Image")["Sprite"] == "Textures/a.png"
    x, y, w, h = page.model.boxes[i]
    assert (x + w / 2, y + h / 2) == pytest.approx((500, 400))
    page.window().grab()


@built
def test_window_bar_start_add_menu_and_align(game, monkeypatch):     # noqa: F811
    """Кнопки самого окна холста, каждая по разу: «Создать холст», «Добавить» с меню, выравнивание."""
    import os
    from animator_hands import Menus
    win, page = game, game.ui_page
    win.resize(1600, 950)
    win.show()
    win.tabs.setCurrentWidget(page)
    made = hands(page)
    wait(lambda: "Создать холст" in made.texts(), 30000)         # холста в сцене нет: вместо поля — кнопка
    pause(500)                                                   # окно-картинка узнаёт свой размер не сразу
    assert page.model.canvas is None
    made.click(made.middle_of("Создать холст"))
    wait(lambda: page.model.canvas is not None, 20000)
    settled(page)
    wait(lambda: "Создать холст" not in made.texts(), 20000)     # холст появился — кнопка ушла, на её месте поле
    menus = Menus(monkeypatch)
    menus.pick = "Кнопка"
    made.click(made.middle_of("＋ Добавить"))
    wait(lambda: "Кнопка" in menus.shown and "Текст" in menus.shown, 20000)
    wait(lambda: len(page.doc.selection["scene"]) == 1 and page.doc.selection["scene"][0] != page.model.canvas, 20000)
    button = page.doc.selection["scene"][0]
    settled(page)
    wait(lambda: "Button" in made.texts(), 20000)                # окно показало новую кнопку: теперь выравнивание доступно
    pause(200)
    count = page.doc.undo.count()
    made.click(made.middle_of("⇤"))                              # к левому краю холста
    settled(page)
    assert page.model.boxes[button][0] == pytest.approx(0) and page.doc.undo.count() == count + 1
    made.click(made.middle_of("⤓"))                              # и к нижнему
    settled(page)
    w, h = page.model.size
    assert page.model.boxes[button][1] + page.model.boxes[button][3] == pytest.approx(h)
    pause(1000)
    if os.environ.get("PG_SHOT"):
        made.view.grab().save(os.environ["PG_SHOT"])
    assert not errors(win), errors(win)


# --- игра ---------------------------------------------------------------------------------------------
CODE = """
using PG.UI;                    // компоненты холста

public partial struct Menu7 : IComponent
{
    public ObjectLink Panel, Bar;
    int n;
    public void Open() { Panel.SetActive(true); Console.WriteLine("OPEN"); }
    public void Volume(float v) { var i = Bar.Get<Image>(); i.FillAmount = v; Bar.Set(i); Console.WriteLine($"VOLUME {v:0.0}"); }
    public void Music(bool on) => Console.WriteLine($"MUSIC {on}");
    void Update(ref Text text) { if (++n == 5) { Panel.SetActive(false); text.Value = "Код"; } }
}
"""


@built
def test_canvas_works_in_game(page, tmp_path):
    """Кнопка, ползунок, галочка, SetActive и скрипт на элементе."""
    win, doc = page.window(), page.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu7.cs").write_text(CODE)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    paint = lambda i, c: [doc.patch("x", "scene", i, ["components", "Image", k], v) for k, v in (("Color", c), ("Radius", 0.0))]      # noqa: E731
    panel, button, bar = put(page, "ui_image", 0, 0, 400, 300), put(page, "ui_button", 600, 0, 400, 300), put(page, "ui_image", 1100, 0, 400, 300)
    for i, c in ((panel, "#ff0000"), (button, "#00ff00"), (bar, "#0000ff")):
        paint(i, c)
    doc.patch("x", "scene", bar, ["components", "Image", "Type"], "Filled")
    text, slider, toggle = put(page, "ui_text", 0, 800, 400, 200), put(page, "ui_slider", 600, 800, 400, 40), put(page, "ui_toggle", 1200, 800, 100, 100)
    doc.select("scene", [text])
    win.inspector.add_component("Menu7")
    for field, value in (("Panel", panel), ("Bar", bar)):
        doc.patch("x", "scene", text, ["components", "Menu7", field], value)
    for i, component, field, call in ((button, "Button", "OnClick", "Open"), (slider, "Slider", "OnChange", "Volume"), (toggle, "Toggle", "OnChange", "Music")):
        doc.patch("x", "scene", i, ["components", component, field], [{"object": text, "call": f"Menu7.{call}", "value": None}])
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    spot = lambda x, y: color(view, x / 1920, y / 1080)          # noqa: E731
    wait(lambda: view.image is not None and spot(700, 50).green() > 200, 20000)
    wait(lambda: spot(200, 50).red() < 200 or spot(200, 50).green() > 60, 10000)       # скрипт спрятал панель
    assert spot(1450, 50).blue() > 200

    def click(x, y):
        for kind in (QEvent.Type.MouseMove, QEvent.Type.MouseButtonPress, QEvent.Type.MouseButtonRelease):
            mouse(view, kind, x / 1920, y / 1080)
            pause(120)
    click(700, 50)
    wait(lambda: spot(200, 50).red() > 200 and spot(200, 50).green() < 60, 10000)      # и кнопка показала
    click(700, 820)
    wait(lambda: any("VOLUME 0.2" in x or "VOLUME 0,2" in x for _l, x in win.lines), 10000)
    wait(lambda: spot(1450, 50).blue() < 200 or spot(1450, 50).red() > 60, 10000)      # полоса укоротилась
    click(1250, 850)
    wait(lambda: any("MUSIC False" in x for _l, x in win.lines), 10000)
    assert not errors(win), errors(win)


@built
def test_game_shows_what_designer_shows(page):
    """Якоря, группы, вложенность: в игре всё стоит там же, где в редакторе."""
    win, doc, want = page.window(), page.doc, {}

    def add(preset, box, shade, parent=None, **image):
        i = put(page, preset, *box, parent=parent)
        for k, v in {"Color": shade, "Radius": 0.0, **image}.items():
            doc.patch("x", "scene", i, ["components", "Image", k], v)
        want[i] = shade
        return i
    a = add("ui_image", (100, 100, 500, 300), "#ff0000")
    add("ui_image", (150, 150, 100, 100), "#00ff00", a)
    stretched = add("ui_image", (300, 150, 200, 100), "#0000ff", a)
    doc.patch("x", "scene", stretched, ["components", "RectTransform"], rects.anchored(rect(win, stretched), "Stretch", "Bottom", rects.box_of(doc.data["scene"], a)))
    column = put(page, "ui_column", 900, 100, 300, 600)
    for shade in ("#ffff00", "#ff00ff", "#00ffff"):
        i = add("ui_image", (0, 0, 120, 80), shade, column)
        doc.patch("x", "scene", i, ["components", "RectTransform", "Size"], [120.0, 80.0])
    grid = put(page, "ui_grid", 1300, 100, 330, 330)
    for shade in ("#800000", "#008000", "#000080", "#808000"):
        add("ui_image", (0, 0, 9, 9), shade, grid)
    settled(page)
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    wait(lambda: view.image is not None and color(view, 200 / 1920, 200 / 1080).green() > 200, 20000)
    pause(300)
    for i, shade in want.items():
        x, y, w, h = page.model.boxes[i]
        corner = color(view, (x + w - 8) / 1920, (y + 8) / 1080) if i == a else color(view, (x + w / 2) / 1920, (y + h / 2) / 1080)
        good = QColor(shade)
        assert max(abs(corner.red() - good.red()), abs(corner.green() - good.green()), abs(corner.blue() - good.blue())) <= 3, (shade, corner.name(), page.model.boxes[i])
    assert not errors(win), errors(win)


NAV = """
public partial struct Menu9 : IComponent
{
    void Update() { Ui.CursorFree = true; }
    public void Pick() => Console.WriteLine("PICKED C");
    public void Back() => Console.WriteLine("BACK");
}
"""


@built
def test_canvas_buttons_for_gamepad_and_keyboard(page, tmp_path):
    """Её 11.12: «у кнопок hover, click, select, disable…» — выбранная стрелками красится SelectedColor, сосед NavDown
    перепрыгивает через кнопку, Enter нажимает, Esc — Canvas.OnBack."""
    win, doc = page.window(), page.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu9.cs").write_text(NAV)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    a, b, c = (put(page, "ui_button", 700, y, 400, 200) for y in (0, 300, 600))
    canvas = next(i for i, e in doc.data["scene"].items() if "Canvas" in e["components"])
    doc.select("scene", [canvas])
    win.inspector.add_component("Menu9")
    for i in (a, b, c):
        doc.patch("x", "scene", i, ["components", "Image", "Color"], "#ffffff")
        doc.patch("x", "scene", i, ["components", "Button", "SelectedColor"], "#ff0000")
    doc.patch("x", "scene", a, ["components", "Button", "NavDown"], c)
    doc.patch("x", "scene", c, ["components", "Button", "OnClick"], [{"object": canvas, "call": "Menu9.Pick", "value": None}])
    doc.patch("x", "scene", canvas, ["components", "Canvas", "OnBack"], [{"object": canvas, "call": "Menu9.Back", "value": None}])
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    spot = lambda x, y: color(view, x / 1920, y / 1080)          # noqa: E731
    wait(lambda: view.image is not None and spot(900, 700).green() > 200, 20000)

    def key(k):
        QTest.keyPress(view, k)
        pause(150)
        QTest.keyRelease(view, k)
        pause(150)
    key(Qt.Key.Key_Down)                                         # первый шаг — на верхнюю кнопку
    wait(lambda: spot(900, 100).green() < 80, 10000)             # выбрана — красная (SelectedColor)
    key(Qt.Key.Key_Down)                                         # NavDown = c: мимо b
    wait(lambda: spot(900, 700).green() < 80, 10000)
    assert spot(900, 400).green() > 200 and spot(900, 100).green() > 200
    key(Qt.Key.Key_Return)
    wait(lambda: any("PICKED C" in x for _l, x in win.lines), 10000)
    key(Qt.Key.Key_Escape)
    wait(lambda: any("BACK" in x for _l, x in win.lines), 10000)
    assert not errors(win), errors(win)


@built
def test_button_sprites_and_sounds_from_real_files(page, tmp_path):
    """ROADMAP, хвост 11.12: SpriteSwap и звук кнопки — на настоящих файлах. Обычная картинка белая, выбранная стрелками —
    синяя (SelectedSprite), Enter — щелчок ClickSound слышен в группе UI микшера."""
    from test_sound import make_wave
    win, doc = page.window(), page.doc
    png(tmp_path / "Textures/plain.png", (255, 255, 255))
    png(tmp_path / "Textures/chosen.png", (0, 0, 255))
    make_wave(tmp_path / "Audio/click.wav", seconds=1.0)
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu9.cs").write_text(NAV)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    button = put(page, "ui_button", 700, 400, 400, 200)
    canvas = next(i for i, e in doc.data["scene"].items() if "Canvas" in e["components"])
    doc.select("scene", [canvas])
    win.inspector.add_component("Menu9")                        # меню: курсор свободен, стрелки выбирают кнопки
    doc.patch("x", "scene", button, ["components", "Image", "Sprite"], "Textures/plain.png")
    doc.patch("x", "scene", button, ["components", "Image", "Color"], "#ffffff")
    for field, value in (("Transition", "SpriteSwap"), ("SelectedSprite", "Textures/chosen.png"), ("ClickSound", "Audio/click.wav")):
        doc.patch("x", "scene", button, ["components", "Button", field], value)
    win.docks["mixer"].show()
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    spot = lambda: color(view, 900 / 1920, 500 / 1080)          # noqa: E731
    wait(lambda: view.image is not None and spot().red() > 200 and spot().blue() > 200, 20000)      # обычная — белая

    def key(k):
        QTest.keyPress(view, k)
        pause(150)
        QTest.keyRelease(view, k)
        pause(150)
    key(Qt.Key.Key_Down)
    wait(lambda: spot().red() < 80 and spot().blue() > 200, 10000)                                   # выбрана — синяя картинка
    level = lambda: win.mixer.level("UI")                       # noqa: E731
    assert level() < .02
    key(Qt.Key.Key_Return)
    wait(lambda: level() > .1, 10000)                                                                # щелчок слышен
    assert not errors(win), errors(win)


FREE = """
public partial struct Menu8 : IComponent
{
    void Start() { Ui.CursorFree = true; }
}
"""


@built
def test_cursor_free_from_start_lets_the_mouse_go(page, tmp_path):
    """Её 11.12: «в редакторе Ui.CursorFree ничего не делает после появления Canvas с кнопками; в сборке всё хорошо».
    В сцене есть герой (мышь обычно ловится щелчком), а меню в Start освобождает курсор: щелчок должен нажать кнопку, а не поймать мышь."""
    win, doc = page.window(), page.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu8.cs").write_text(FREE)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    presets.create(doc, "hero3")
    put(page, "ui_button", 700, 400, 400, 200)
    canvas = next(i for i, e in doc.data["scene"].items() if "Canvas" in e["components"])
    doc.select("scene", [canvas])
    win.inspector.add_component("Menu8")
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    wait(lambda: view.image is not None, 20000)
    pause(800)
    assert view.cursor_free
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=view.rect().center())
    pause(200)
    assert not view.grab_mouse.active and view.cursor().shape() != Qt.CursorShape.BlankCursor
    assert not errors(win), errors(win)


GO = """
public partial struct GoMenu : IComponent
{
    public int Frames;
    void Update() { if (++Frames == 40) Scenes.Load(new SceneLink("Menu")); }
}
"""

BACK = """
public partial struct PlayAgain : IComponent
{
    public int Frames;
    void Update() { if (++Frames == 40) { Ui.CursorFree = false; Scenes.Load(new SceneLink("Game")); } }
}
"""


@built
def test_cursor_frees_after_switching_to_a_menu_scene(page, tmp_path):
    """Её путь: играла в сцене с героем (мышь поймана), игра перешла в сцену меню, где Start ставит Ui.CursorFree = true."""
    import json
    win, doc = page.window(), page.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu8.cs").write_text(FREE)
    (tmp_path / "Scripts/GoMenu.cs").write_text(GO)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    put(page, "ui_button", 700, 400, 400, 200)
    canvas = next(i for i, e in doc.data["scene"].items() if "Canvas" in e["components"])
    doc.select("scene", [canvas])
    win.inspector.add_component("Menu8")
    from pg_editor.core.document import Document
    menu = Document()
    menu.reset(json.loads(json.dumps(doc.data)))
    menu.save(tmp_path / "Scenes/Menu.pgscene")                   # копия: открытая сцена остаётся своей
    for i in [i for i, e in doc.data["scene"].items() if "RectTransform" in e["components"]]:
        doc.patch("x", "scene", i, ["active"], False)
    hero = presets.create(doc, "hero3")
    doc.select("scene", [hero])
    win.inspector.add_component("GoMenu")
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    wait(lambda: view.image is not None, 20000)
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=view.rect().center())
    assert view.grab_mouse.active                                   # герой: мышь поймана
    wait(lambda: view.cursor_free, 20000)                           # сцена меню: курсор свободен
    pause(300)
    assert not view.grab_mouse.active and view.cursor().shape() != Qt.CursorShape.BlankCursor
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=view.rect().center())
    pause(200)
    assert not view.grab_mouse.active                               # щелчок по меню мышь не ловит
    assert not errors(win), errors(win)


@built
def test_closing_the_menu_hides_the_cursor_again(page, tmp_path):
    """Её 11.12 («курсор даже не убирается, а в сборке всё хорошо»): играла со сцены меню — героя в ней нет; кнопка ставит
    Ui.CursorFree = false и грузит сцену с героем. В сборке мышь сразу его — и в редакторе так же, без щелчка."""
    import json
    from pg_editor.core.document import Document
    win, doc = page.window(), page.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu8.cs").write_text(FREE)
    (tmp_path / "Scripts/PlayAgain.cs").write_text(BACK)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    level = Document()
    level.reset({"scene": {}})
    presets.create(level, "hero3")
    level.save(tmp_path / "Scenes/Game.pgscene")
    put(page, "ui_button", 700, 400, 400, 200)
    canvas = next(i for i, e in doc.data["scene"].items() if "Canvas" in e["components"])
    doc.select("scene", [canvas])
    win.inspector.add_component("Menu8")
    win.inspector.add_component("PlayAgain")
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    wait(lambda: view.cursor_free, 20000)
    assert not view.grab_mouse.active
    wait(lambda: view.grab_mouse.active, 20000)                     # сцена с героем: мышь поймана сама
    assert view.cursor().shape() == Qt.CursorShape.BlankCursor and not errors(win), errors(win)


@built
def test_canvas_first_selected_button(page, tmp_path):
    """Её 11.12: «у канваса нельзя задать стартовую кнопку для геймпада или клавиатуры» — Canvas.FirstSelected."""
    win, doc = page.window(), page.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu9.cs").write_text(NAV)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    a, b, c = (put(page, "ui_button", 700, y, 400, 200) for y in (0, 300, 600))
    canvas = next(i for i, e in doc.data["scene"].items() if "Canvas" in e["components"])
    doc.select("scene", [canvas])
    win.inspector.add_component("Menu9")
    for i in (a, b, c):
        doc.patch("x", "scene", i, ["components", "Image", "Color"], "#ffffff")
        doc.patch("x", "scene", i, ["components", "Button", "SelectedColor"], "#ff0000")
    doc.patch("x", "scene", canvas, ["components", "Canvas", "FirstSelected"], b)
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    spot = lambda x, y: color(view, x / 1920, y / 1080)          # noqa: E731
    wait(lambda: view.image is not None and spot(900, 700).green() > 200, 20000)
    QTest.keyPress(view, Qt.Key.Key_Down)
    pause(150)
    QTest.keyRelease(view, Qt.Key.Key_Down)
    wait(lambda: spot(900, 400).green() < 80, 10000)             # первой выбрана средняя — FirstSelected, а не верхняя
    assert spot(900, 100).green() > 200 and not errors(win), errors(win)


def test_same_number_typed_for_two_buttons_reaches_both(page):
    """Её 11.12: две кнопки, Hover Scale — у первой уже было 1.1, ввела 1.1, вторая не приняла. Разное у выделенных — «—»,
    и введённое число ложится на всех, даже совпавшее с показанным; у векторов — по своей оси."""
    from PyQt6.QtTest import QTest
    win, doc = page.window(), page.doc
    a, b = put(page, "ui_button", 100, 100), put(page, "ui_button", 400, 100)
    doc.patch("x", "scene", a, ["components", "Button", "HoverScale"], 1.1)
    doc.select("scene", [b, a])                                  # показывается последний — у него уже 1.1
    win.inspector.edits.patch([b, a], ("components", "Button", "HoverScale"), 1.1)       # ввели то же число, что показано, — ложится всем
    assert [doc.data["scene"][i]["components"]["Button"]["HoverScale"] for i in (a, b)] == [1.1, 1.1]
    doc.patch("x", "scene", b, ["components", "RectTransform", "Size"], [300.0, 60.0])
    shown = doc.data["scene"][a]["components"]["RectTransform"]["Position"]
    run(win, "set_many", ids=[b, a], component="RectTransform", field="Position", value=[int(shown[0]) + 5, shown[1]])     # поменяли только Pos X
    rects_now = [doc.data["scene"][i]["components"]["RectTransform"] for i in (a, b)]
    assert {r["Position"][0] for r in rects_now} == {int(shown[0]) + 5}           # Pos X — у обеих
    assert [r["Size"] for r in rects_now] == [[200.0, 100.0], [300.0, 60.0]]      # размеры — свои, как были