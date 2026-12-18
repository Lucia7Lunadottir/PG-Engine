"""Дизайнер страниц: правка HTML мышью. Раскладывает настоящий движок."""
import os
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from page_hands import PageHands
from pg_editor.core import html_edit
from pg_editor.app.page_model import SNIPPETS
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401

HTML = """<html><body>
<!-- не трогать -->
<style>.card { background: #ff0000; width: 200px; height: 100px }</style>
<div id="free" class="card" style="position: absolute; left: 100px; top: 50px"></div>
<div id="list" style="position:absolute; left:500px; top:100px; width:300px">
  <div id="a" style="height: 40px">Раз</div>
  <div id="b" style="height: 40px">Два</div>
  <div id="c" style="height: 40px">Три</div>
</div>
</body></html>
"""


@pytest.fixture
def page(game, tmp_path):                                        # noqa: F811
    (tmp_path / "Pages").mkdir()
    (tmp_path / "Pages/m.html").write_text(HTML)
    game.resize(1600, 900)
    game.show()
    game.pages.open(tmp_path / "Pages/m.html")
    model = game.ui_page.pages.model
    wait(lambda: model.elements)
    assert game.tabs.currentWidget() is game.ui_page and game.ui_page.stack.currentWidget() is game.page_designer.host     # окно — на своём месте
    settled(game.ui_page.pages)
    return game.ui_page.pages


def settled(page):
    """Дождаться, пока движок разложит последнюю правку и окно страницы (оно на C#) это покажет."""
    win = page.host.window()
    pause(60)
    wait(lambda: not win.pages.link.busy)
    wait(lambda: not win.extensions.busy, 20000)
    pause(150)


def hands(page):
    """Руки у окна страницы: одни на тест."""
    win = page.host.window()
    if not hasattr(win, "_page_hands"):
        win._page_hands = PageHands(win)
    return win._page_hands


def drag(page, start, end):
    hands(page).drag(start, end)
    settled(page)


def find(page, name):
    return next(index for index, element in enumerate(page.model.elements) if element["id"] == name)


def point(page, name, x=.5, y=.5):
    left, top, width, height = page.model.elements[find(page, name)]["box"]
    return hands(page).at(left + width * x, top + height * y)


def click(page, name):
    settled(page)
    hands(page).click(point(page, name))
    settled(page)


# --- правка текста -----------------------------------------------------------------------
@pytest.mark.parametrize("tag,name,value,want", [
    ("<div>", "id", "a", '<div id="a">'), ("<div id=x class='y z'>", "class", "n", '<div id=x class="n">'), ('<div id="x">', "id", None, "<div>"),
    ("<input disabled>", "disabled", None, "<input>"), ("<div>", "onclick", 'A("б")', '<div onclick="A(&quot;б&quot;)">')])
def test_attribute(tag, name, value, want):
    assert html_edit.attribute(f"  {tag}</div>", [2, 2 + len(tag), 0, 0], name, value) == f"  {want}</div>"


def test_engine_absent_is_fine(win):
    win.ui_page.pages.model.add("div")
    win.ui_page.pages.model.remove()


# --- мышь -----------------------------------------------------------------------------------
@built
def test_free_element_is_dragged_and_undone(page):
    click(page, "free")
    assert page.model.element["id"] == "free"
    drag(page, point(page, "free"), point(page, "free") + QPointF(60, 30))
    settled(page)
    x, y, width, height = page.model.element["box"]
    assert x > 120 and y > 60 and (width, height) == (200, 100)
    assert "<!-- не трогать -->" in page.model.html and f"left: {round(x)}px" in page.model.html
    page.host.window().doc.undo.undo()
    settled(page)
    assert page.model.html == HTML and page.model.elements[find(page, "free")]["box"][:2] == [100, 50]


@built
def test_resize_by_corner_and_by_left(page):
    click(page, "free")
    corner = point(page, "free", 1, 1)
    drag(page, corner, corner + QPointF(40, 40))
    settled(page)
    x, y, width, height = page.model.element["box"]
    assert (x, y) == (100, 50) and width > 220 and height > 120
    left = point(page, "free", 0, .5)
    drag(page, left, left - QPointF(30, 0))
    settled(page)
    assert page.model.element["box"][0] < 95 and abs(sum(page.model.element["box"][::2]) - (x + width)) <= 1


@built
def test_list_item_is_reordered(page):
    click(page, "a")
    drag(page, point(page, "a"), point(page, "c", .5, .9))
    settled(page)
    order = [element["id"] for element in page.model.elements if element["id"] in "abc" and element["id"]]
    assert order == ["b", "c", "a"] and page.model.element["id"] == "a"
    assert page.model.html.count("Раз") == 1


@built
@pytest.mark.parametrize("kind", SNIPPETS)
def test_everything_can_be_added_and_removed(page, kind):
    before = page.model.html
    click(page, "list")
    page.model.select(find(page, "list"))
    page.model.add(kind)
    settled(page)
    new = page.model.element
    assert new and page.model.elements[new["parent"]]["id"] == "list" and not new["id"]
    page.model.remove()
    settled(page)
    assert "".join(page.model.html.split()) == "".join(before.split())
    page.host.window().doc.undo.undo()
    page.host.window().doc.undo.undo()
    assert page.model.html == before


@built
def test_tree_nests_wraps_and_refuses_itself(page):
    page.model.move(find(page, "free"), find(page, "list"), "into")
    settled(page)
    assert page.model.elements[page.model.elements[find(page, "free")]["parent"]]["id"] == "list"
    html = page.model.html
    page.model.move(find(page, "list"), find(page, "free"), "into")
    assert page.model.html == html
    page.model.select(find(page, "b"))
    page.model.wrap()
    settled(page)
    element_b = page.model.elements[find(page, "b")]
    assert not page.model.elements[element_b["parent"]]["id"] and len([row for row in page.model.look.state()["rows"] if row["parent"] == 0]) == 1


@built
def test_text_beside_icon_is_edited(page):
    page.model.write("<body><div id=x><b>★</b> Играть </div></body>")
    settled(page)
    element_index = next(index for index, element in enumerate(page.model.elements) if element["text"] == "Играть")
    page.model.select(element_index)
    assert page.model.can_write()
    page.model.set_text("Начать")
    settled(page)
    assert "<b>★</b> Начать </div>" in page.model.html and page.model.element["text"] == "Начать"
    page.model.set_style({"color": "#ff0000"})
    settled(page)
    assert '<span style="color: #ff0000">Начать</span>' in page.model.html


@built
def test_properties_panel_follows_the_page(page):
    """Во вкладке «Свойства» всегда окно на C#: стили элемента страницы оно показывает само (PageStylePage)."""
    win = page.host.window()
    wait(lambda: "builtin:inspector" in win.extensions.windows.views, 30000)
    assert win.properties.count() == 1                           # прежней панели стилей на Qt больше нет
    for show in (lambda: win.tabs.setCurrentWidget(win.ui_page), lambda: win.tabs.setCurrentIndex(0), lambda: win.pages.open_key("")):
        show()
        assert win.properties.currentWidget() is win.inspector.host


@built
def test_delete_key_works_only_on_the_page(page):
    win = page.host.window()
    click(page, "b")
    scene = dict(win.doc.data["scene"])
    view = hands(page).view
    hands(page).move(point(page, "b"), Qt.MouseButton.NoButton)  # клавиши идут окну, над которым мышь
    view.setFocus()
    QTest.keyClick(view, Qt.Key.Key_Delete)
    settled(page)
    assert "Два" not in page.model.html and win.doc.data["scene"] == scene


# --- файлы ------------------------------------------------------------------------------------
@built
def test_save_and_changes_from_outside(page, tmp_path):
    win, file = page.host.window(), tmp_path / "Pages/m.html"
    file.write_text(HTML.replace("Раз", "Снаружи"))              # поправили в другой программе
    win.pages.look_at_disk()
    settled(page)
    assert "Снаружи" in page.model.html
    page.model.select(find(page, "b"))
    page.model.set_text("Здесь")
    win.pages.look_at_disk()
    assert "Здесь" in page.model.html                            # свою правку не теряем
    win.pages._save()
    assert "Здесь" in file.read_text() and "Снаружи" in file.read_text()
    settled(page)
    page.model.set_text("Ещё")
    file.write_text("чужое")
    win.pages._save()
    assert file.read_text() == "чужое"                           # и чужую не затираем
    copy = next(path for path in (tmp_path / "Pages").iterdir() if path.name.startswith("m ("))
    assert "Ещё" in copy.read_text()


@built
def test_new_page_and_back_to_canvas(game, tmp_path):            # noqa: F811
    game.pages.new()
    wait(lambda: game.ui_page.pages.model.elements)
    assert (tmp_path / "Pages/Меню.html").exists() and game.ui_page.stack.currentIndex() == 1
    game.pages.open_key("")
    assert game.ui_page.stack.currentIndex() == 0


@built
def test_plus_is_a_menu_of_canvas_and_page(game, tmp_path, monkeypatch):      # noqa: F811
    """Её 16.12: «＋» на вкладке «Интерфейс» молча создавал страницу HTML с меню, а она ждала новый холст. Теперь он спрашивает.
    Полоса «что открыто / ＋ / экран» — на C#, над окном холста и над окном страницы; щёлкаем по ней мышью."""
    from animator_hands import Menus
    from canvas_hands import CanvasHands
    from pg_editor.core import rects
    page = game.ui_page
    game.resize(1600, 950)
    game.show()
    game.tabs.setCurrentWidget(page)
    made = CanvasHands(game)
    wait(lambda: "＋" in made.texts() and "Холст сцены" in made.texts(), 30000)       # холстов нет: «Холст сцены» в списке
    pause(500)
    menus = Menus(monkeypatch)
    plus = made.middle_of("＋")
    made.click(plus)                                              # меню без выбора ничего не создаёт
    wait(lambda: menus.shown == ["Холст (Canvas)", "Страница HTML"], 20000)
    pause(300)
    assert not rects.canvases(game.doc.data["scene"]) and not list(tmp_path.rglob("*.html"))
    menus.pick = "Холст (Canvas)"
    made.click(plus)
    wait(lambda: len(rects.canvases(game.doc.data["scene"])) == 1, 20000)
    assert page.model.canvas in rects.canvases(game.doc.data["scene"]) and page.stack.currentIndex() == 0
    assert not list(tmp_path.rglob("*.html"))
    wait(lambda: "▭  Canvas" in made.texts(), 20000)             # новый холст — в списке «что открыто»
    pause(300)
    menus.pick = "Страница HTML"
    made.click(made.middle_of("＋"))
    wait(lambda: list(tmp_path.rglob("*.html")), 20000)
    wait(lambda: page.stack.currentIndex() == 1, 20000)


def test_bar_commands_open_and_screen(game, tmp_path):           # noqa: F811
    """Команды полосы: открыть холст или страницу по ключу, экран для проверки."""
    from helpers import run
    from pg_editor.core import presets
    page = game.ui_page
    (tmp_path / "Pages").mkdir()
    (tmp_path / "Pages/m.html").write_text(HTML)
    canvas = presets.create(game.doc, "canvas")
    game.pages.open_key("")
    state = run(game, "interface_state")
    keys = [item_key for item_key, _t in state["items"]]
    assert f"canvas:{canvas}" in keys and "page:Pages/m.html" in keys and state["chosen"] == f"canvas:{canvas}"
    run(game, "interface_open", key="page:Pages/m.html")
    assert page.stack.currentIndex() == 1 and run(game, "interface_state")["chosen"] == "page:Pages/m.html"
    run(game, "interface_screen", number=1)                       # Steam Deck 1280×800
    assert page.model.screen == (1280, 800) and page.pages.model.look.screen == (1280.0, 800.0)
    assert run(game, "interface_state")["screen"] == "1"
    run(game, "interface_open", key=f"canvas:{canvas}")
    assert page.stack.currentIndex() == 0


EVENTS_CODE = """
public partial struct Menu7 : IComponent
{
    public void Open() { }
    public void Volume(float v) { }
    public void Name(string text) { }
}
"""


@built
def test_events_card_picks_a_method_and_its_value(page, tmp_path):
    """Её 16.12: «для UI документа нужна панель с Event для кнопок… чтобы было удобно и в инспекторе». Вместо строки
    onclick руками — карточка «События»: метод из списка и поле его значения."""
    from test_inspector_widgets import view_of
    win = page.host.window()
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu7.cs").write_text(EVENTS_CODE)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    view = view_of(win)
    click(page, "free")
    wait(lambda: view.widget_of("Нажали", "select") is not None, 20000)
    assert any("События" in text for text in view.texts()) and view.widget_of("onclick", "line") is None     # строки руками больше нет
    if os.environ.get("PG_SHOT"):
        win.docks["inspector"].resize(420, 1200)
        pause(300)
        win.docks["inspector"].grab().save(os.environ["PG_SHOT"])
    assert view.widget_of("Значение поменяли", "select") is None                          # у div значения нет: onchange — только у поля и списка
    onclick = lambda: page.model.element["attributes"].get("onclick", "")                 # noqa: E731

    def ready():
        """Страницу разложили заново, и «Свойства» перестроились: теперь в них можно щёлкать и печатать."""
        settled(page)
        wait(lambda: not win.extensions.busy, 20000)
        pause(300)

    def choose(method):
        ready()
        box = view.widget_of("Нажали", "select")
        assert box.findData(method) >= 0, [box.itemData(step) for step in range(box.count())][:20]
        box.activated.emit(box.findData(method))

    count = win.doc.undo.count()
    choose("Menu7.Volume")                                        # методу нужно число: оно сразу в скобках
    wait(lambda: onclick() == "Menu7.Volume(0)", 20000)
    assert win.doc.undo.count() == count + 1
    wait(lambda: view.widget_of("с каким значением", "line") is not None, 20000)

    def type_value(text):
        ready()
        box = view.widget_of("с каким значением", "line")
        box.setText(text)
        box.setModified(True)
        box.editingFinished.emit()

    type_value("0,5")                                             # запятая — тоже число
    wait(lambda: onclick() == "Menu7.Volume(0.5)", 20000)
    type_value("громко")                                          # не число — не записывается
    pause(400)
    assert onclick() == "Menu7.Volume(0.5)"
    choose("Menu7.Open")                                          # методу ничего не нужно: скобок и поля значения нет
    wait(lambda: onclick() == "Menu7.Open", 20000)
    wait(lambda: view.widget_of("с каким значением", "line") is None, 20000)
    assert 'onclick="Menu7.Open"' in win.doc.data["pages"][page.model.file]["html"]
    choose("Menu7.Name")                                          # текст — в кавычках
    wait(lambda: onclick() == "Menu7.Name('')", 20000)
    box = view.widget_of("Нажали", "select")
    assert box.itemText(box.findData("-")) == "Ничего"
    choose("-")                                                   # «Ничего» — атрибута нет
    wait(lambda: onclick() == "", 20000)
    assert "onclick" not in win.doc.data["pages"][page.model.file]["html"]
    assert not errors(win), errors(win)


# --- в игре -------------------------------------------------------------------------------------
@built
def test_fields_work_in_game(game, tmp_path):                    # noqa: F811
    from pg_editor.core import presets
    (tmp_path / "Pages").mkdir()
    (tmp_path / "Pages/f.html").write_text("""<div style="position:absolute;inset:0;background:#000"><input id="n" onchange="Form5.Name" style="width:100%;height:200px">
        <input type="checkbox" onchange="Form5.Check" style="width:100%;height:200px"></div>""")
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Form5.cs").write_text("public partial struct Form5 : IComponent { public void Name(string v) => Console.WriteLine($\"NAME {v}\"); public void Check(bool v) => Console.WriteLine($\"CHECK {v}\"); void Update() { } }")
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    assert not errors(game), errors(game)
    item = presets.create(game.doc, "empty")
    game.doc.select("scene", [item])
    for name in ("UiDocument", "Form5"):
        game.inspector.add_component(name)
    game.doc.patch("x", "scene", item, ["components", "UiDocument", "Page"], "Pages/f.html")
    play(game)
    from test_ui import mouse
    from PyQt6.QtCore import QEvent
    pause(800)
    for y in (.1, .35):
        for kind in (QEvent.Type.MouseMove, QEvent.Type.MouseButtonPress, QEvent.Type.MouseButtonRelease):
            mouse(game.game_view, kind, .5, y)
            pause(150)
        if y == .1:
            QTest.keyClicks(game.game_view, "Lira")
            pause(300)
            QTest.keyClick(game.game_view, Qt.Key.Key_Backspace)
            pause(300)
    wait(lambda: any("CHECK True" in x for _l, x in game.lines), 10000)
    said = [x for _l, x in game.lines if x.startswith("NAME")]
    assert said[-2:] == ["NAME Lira", "NAME Lir"], said
    assert not errors(game), errors(game)


@built
def test_new_properties_show_the_element_styles(page):
    """Её 14.12 (переезд «Свойств»): стили элемента страницы — в новых «Свойствах» на C#, без перехода в старые."""
    from test_inspector_widgets import view_of
    win = page.host.window()
    view = view_of(win)
    click(page, "free")
    wait(lambda: view.widget_of("width", "line") is not None, 20000)
    settled(page)                                                            # «Свойства» перестроились под выделенный элемент
    pause(300)
    width = view.widget_of("width", "line")
    assert width.text() == "" and width.placeholderText() == "200px"         # из CSS — серым
    ident = view.widget_of("id", "line")                                     # её 15.12, снимок: поля атрибутов уходили под правый край панели
    edge = ident.mapTo(view, ident.rect().topRight()).x()
    assert edge <= view.width() - 10, (edge, view.width())
    if os.environ.get("PG_SHOT"):                                            # снимок «как видит она»
        win.docks["inspector"].grab().save(os.environ["PG_SHOT"])
    count = win.doc.undo.count()
    width.setText("50%")
    width.setModified(True)
    width.editingFinished.emit()
    settled(page)
    wait(lambda: page.model.element["box"][2] == 640, 20000)
    assert win.doc.undo.count() == count + 1
    wait(lambda: view.widget_of("id", "line") is not None and view.widget_of("id", "line").text() == "free", 20000)
    click(page, "b")
    wait(lambda: view.widget_of("id", "line") is not None and view.widget_of("id", "line").text() == "b", 20000)   # идёт за выделенным
    win.tabs.setCurrentIndex(0)
    wait(lambda: view.widget_of("width", "line") is None, 20000)              # ушли со страницы — снова объект сцены
    assert not errors(win), errors(win)


def test_page_elements_for_the_events_list(game, tmp_path):     # noqa: F811
    """Список «Element» у события UI Document: вся страница и элементы с id — из файла страницы объекта."""
    from pg_editor.core import field_choices, presets
    (tmp_path / "Pages").mkdir()
    (tmp_path / "Pages/menu.html").write_text('<div class="menu"><button id="play">Играть</button>\n<button>Без id</button><input id=\'name\'></div>')
    item = presets.create(game.doc, "empty")
    game.doc.select("scene", [item])
    game.inspector.add_component("UiDocument")
    choices = lambda: field_choices.choices(game.doc, game.workspace.project, item, "page_element")     # noqa: E731
    assert choices() == [("*", "вся страница")]                   # страница не выбрана
    game.doc.patch("x", "scene", item, ["components", "UiDocument", "Page"], "Pages/menu.html")
    assert choices() == [("*", "вся страница"), ("play", "play  ·  button «Играть»"), ("name", "name  ·  input")]
    from helpers import run
    assert run(game, "choices", id=item, component="UiDocument", field="Events", kind="page_element")[1] == ["play", "play  ·  button «Играть»"]


EVENTS_ON_DOCUMENT = """
public partial struct Menu8 : IComponent
{
    public void Play() => Console.WriteLine("PLAY");
    public void Name(string text) => Console.WriteLine($"NAME {text}");
    public void Close() => Console.WriteLine("CLOSE");
}
"""


@built
def test_events_on_ui_document_work_in_game(game, tmp_path):    # noqa: F811
    """Её 16.12: «про onClick и onBack — я предлагала на сам UI Document такое повесить». В HTML событий нет вовсе:
    что вызвать, сказано в поле Events компонента — и оно срабатывает в игре. «Назад» слушает только меню
    (страница с autofocus или со свободным курсором) — как и onback."""
    from PyQt6.QtCore import QEvent
    from pg_editor.core import presets
    from test_inspector_widgets import view_of
    from test_ui import mouse
    win = game
    (tmp_path / "Pages").mkdir()
    (tmp_path / "Pages/e.html").write_text("""<div style="position:absolute;inset:0;background:#000">
        <button id="play" autofocus style="width:100%;height:200px"><p>Играть</p></button><input id="who" style="width:100%;height:200px"></div>""")
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Menu8.cs").write_text(EVENTS_ON_DOCUMENT)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    item = presets.create(win.doc, "empty")
    win.doc.select("scene", [item])
    for name in ("UiDocument", "Menu8"):
        win.inspector.add_component(name)
    win.doc.patch("x", "scene", item, ["components", "UiDocument", "Page"], "Pages/e.html")
    call = lambda method: [{"object": item, "call": method, "value": None}]      # noqa: E731
    events = [{"Element": "play", "On": "Click", "Call": call("Menu8.Play")}, {"Element": "who", "On": "Change", "Call": call("Menu8.Name")},
              {"Element": "*", "On": "Back", "Call": call("Menu8.Close")}]
    win.doc.patch("x", "scene", item, ["components", "UiDocument", "Events"], events)
    view = view_of(win)                                           # в «Свойствах» — список строк с выбором элемента и события
    wait(lambda: view.widget_of("Element", "select") is not None, 20000)
    element = view.widget_of("Element", "select")
    assert [element.itemData(step) for step in range(element.count())] == ["*", "play", "who"]
    assert element.itemText(1) == "play  ·  button" and view.widget_of("On", "select").findData("Back") >= 0
    play(win)
    pause(800)
    for y in (.1, .35):                                           # кнопка (щелчок попадает в её надпись <p>), потом поле ввода
        for kind in (QEvent.Type.MouseMove, QEvent.Type.MouseButtonPress, QEvent.Type.MouseButtonRelease):
            mouse(win.game_view, kind, .5, y)
            pause(150)
    wait(lambda: any(x == "PLAY" for _l, x in win.lines), 10000)
    QTest.keyClicks(win.game_view, "Lira")
    wait(lambda: any(x == "NAME Lira" for _l, x in win.lines), 10000)

    def escape():
        QTest.keyPress(win.game_view, Qt.Key.Key_Escape)
        pause(150)
        QTest.keyRelease(win.game_view, Qt.Key.Key_Escape)
        pause(150)
    assert not any(x == "CLOSE" for _l, x in win.lines)           # пока «Назад» не нажимали, его событие молчит
    escape()                                                      # «Назад»: в HTML onback нет — срабатывает событие всей страницы
    wait(lambda: any(x == "CLOSE" for _l, x in win.lines), 10000)
    assert [x for _l, x in win.lines].count("PLAY") == 1          # один щелчок — один вызов
    assert not errors(win), errors(win)


@built
def test_page_window_list_menus_and_text(page, monkeypatch):
    """Само окно страницы, каждая его часть по разу: список элементов, меню «Добавить», меню элемента, двойной щелчок."""
    from animator_hands import Menus
    win, made = page.host.window(), hands(page)
    menus = Menus(monkeypatch)
    wait(lambda: "div#free" in made.texts() and "div#b  «Два»" in made.texts(), 20000)       # слева — список элементов
    assert made.box_of("div#b  «Два»")[0] < 220 < made.frame()[0]            # список — узкая колонка слева, страница — справа от неё
    made.click(made.middle_of("div#b  «Два»"))                    # щелчок в списке выделяет элемент страницы
    wait(lambda: page.model.element is not None and page.model.element["id"] == "b", 20000)
    settled(page)
    if os.environ.get("PG_SHOT"):
        made.view.grab().save(os.environ["PG_SHOT"])
    count = len(page.model.elements)
    menus.pick = "Кнопка"
    made.click(made.middle_of("＋ Добавить"))
    wait(lambda: "Кнопка" in menus.shown and "Пустышка" in menus.shown, 20000)
    wait(lambda: "<button>Кнопка</button>" in page.model.html, 20000)
    settled(page)
    assert len(page.model.elements) > count and page.model.html.index("Два") < page.model.html.index("<button>Кнопка</button>")     # после выделенного
    menus.pick = "Дублировать"
    wait(lambda: "button  «Кнопка»" in made.texts() and "div#c  «Три»" in made.texts(), 20000)     # список в окне уже с новой кнопкой
    pause(200)
    made.right_click(made.middle_of("div#c  «Три»"))              # меню элемента в списке
    wait(lambda: menus.shown == ["Вложить в пустышку", "Дублировать", "Удалить"], 20000)
    wait(lambda: page.model.html.count("Три") == 2, 20000)
    settled(page)
    click(page, "a")                                              # двойной щелчок по элементу — поле «Надпись» над страницей
    hands(page).click(point(page, "a"))
    wait(lambda: "Надпись" in made.texts(), 20000)
    wait(lambda: made.view.keys.typing, 20000)
    made.view.setFocus()
    QTest.keyClicks(made.view, "!")
    QTest.keyClick(made.view, Qt.Key.Key_Return)
    wait(lambda: "Раз!" in page.model.html, 20000)
    assert not errors(win), errors(win)
