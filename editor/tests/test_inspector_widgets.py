"""«Свойства (новые)» настоящими виджетами Qt: дерево элементов из C# (PG.Ui/UiWidgets.cs) → виджеты, правки — обратно, с отменой."""
from PyQt6.QtWidgets import QCheckBox, QComboBox

from pg_editor.core import presets
from pg_editor.widgets.fields import EDITORS
from pg_editor.panels.extensions.widget_view import WidgetView, kind
from test_engine import built, wait
from test_play import errors, game, pause                        # noqa: F401
from test_assets import blender, painted_glb                     # noqa: F401

VIEW = "builtin:inspector"


def view_of(win):
    wait(lambda: VIEW in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[VIEW]
    assert isinstance(view, WidgetView)
    return view


@built
def test_fields_are_real_widgets_and_edit_with_undo(game):      # noqa: F811
    win = game
    view = view_of(win)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: view.widget_of("Intensity") is not None, 20000)
    assert "Light" in view.texts() and "Transform" in view.texts() and "▾" in view.texts()      # шапка как у старых: стрелка отдельно от имени
    light = lambda: win.doc.data["scene"][lamp]["components"]["Light"]     # noqa: E731
    # число — тем же полем, что в старых «Свойствах» (его тянут мышью и печатают)
    field = view.widget_of("Intensity", "float")
    assert isinstance(field, EDITORS["float"])
    count = win.doc.undo.count()
    field.edited.emit(4.5)
    wait(lambda: light()["Intensity"] == 4.5, 20000)
    assert win.doc.undo.count() == count + 1
    # галочка
    shadows, before = view.widget_of("Cast Shadows", "check"), light()["CastShadows"]
    assert isinstance(shadows, QCheckBox)
    shadows.click()
    wait(lambda: light()["CastShadows"] != before, 20000)
    # список
    kinds = view.widget_of("Type", "select")
    assert isinstance(kinds, QComboBox) and kinds.findData("Point") >= 0
    kinds.activated.emit(kinds.findData("Point"))
    wait(lambda: light()["Type"] == "Point", 20000)
    # правка снаружи видна в виджете, а то, что печатают сейчас, не сбивается
    win.doc.patch("x", "scene", lamp, ["components", "Light", "Intensity"], 7.0)
    wait(lambda: view.widget_of("Intensity", "float").box.value() == 7, 20000)
    win.doc.undo.undo()
    assert not errors(win), errors(win)


@built
def test_foldout_closes_and_the_same_widgets_stay(game):         # noqa: F811
    """Свернули раздел — поля спрятаны; развернули — это те же виджеты, а не новые."""
    win = game
    view = view_of(win)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: view.widget_of("Intensity") is not None, 20000)
    field = view.widget_of("Intensity", "float")
    view.widget_of("Light").click()
    wait(lambda: not field.isVisibleTo(view), 20000)
    wait(lambda: "▸" in view.texts(), 20000)
    view.widget_of("Light").click()
    wait(lambda: field.isVisibleTo(view), 20000)
    assert view.widget_of("Intensity", "float") is field


def test_kinds_of_elements():
    assert kind({"t": "input", "a": {"type": "checkbox"}}) == "check"
    assert kind({"t": "select"}) == "select" and kind({"t": "p", "x": "a"}) == "label"
    assert kind({"t": "div", "c": ["unity-base-field"], "n": [{"t": "p"}]}) == "row"
    assert kind({"t": "div", "c": ["pg-strip-field"], "a": {"type": "ramp"}, "n": [{"t": "div"}]}) == "ramp"
    assert kind({"t": "div", "c": ["pg-strip-field"], "a": {"type": "gradient"}, "n": [{"t": "div"}]}) == "gradient"
    assert kind({"t": "div", "c": ["pg-wave"], "n": [{"t": "div"}]}) == "drawn"


@built
def test_looks_like_the_old_properties(game):                   # noqa: F811
    """Её слова 10.12: «Новые Свойства… красоты больше нет». Те же редакторы и имена из style.qss, что у старых «Свойств»."""
    from PyQt6.QtWidgets import QSlider, QWidget
    win = game
    view = view_of(win)
    lamp = presets.create(win.doc, "spot")
    win.doc.select("scene", [lamp])
    wait(lambda: view.widget_of("Intensity") is not None, 20000)
    position = view.widget_of("Position", "vec3")
    assert isinstance(position, EDITORS["vec3"]) and [box.property("axis") for box in position.boxes] == ["X", "Y", "Z"]
    assert {widget.objectName() for widget in view.findChildren(QWidget)} >= {"card", "cardHead", "cardTitle", "addComponent"}
    assert view.widget_of("Softness", "slider-float").findChildren(QSlider)
    place = lambda: win.doc.data["scene"][lamp]["components"]["Transform"]["Position"]     # noqa: E731
    before = list(place())
    position.boxes[1].setValue(2.5)                              # одна ось — правится только она
    wait(lambda: place()[1] == 2.5, 20000)
    assert place()[0] == before[0] and place()[2] == before[2]


def test_links_and_material_balls_use_the_old_editors():
    """Её 10.12: в новых «Свойствах» нет превью материалов и панели поиска — ссылки теперь редакторами старых (шарик, ⊙ с поиском)."""
    from pg_editor.panels.extensions.widget_kinds import _component
    from pg_editor.panels.extensions.widget_look import reshape
    field = {"k": "f", "t": "div", "c": ["unity-asset-field"], "n": [{"k": "l", "t": "p", "x": "Material"},
             {"k": "s", "t": "select", "a": {"value": "Red.pgmat", "accept": "pgmat"}}, {"k": "p", "t": "button", "c": ["pg-ping"], "x": "◎"}]}
    card = {"k": "m", "t": "div", "c": ["pg-card", "pg-material"], "a": {"title": "Red.pgmat"},
            "n": [{"k": "t", "t": "button", "c": ["unity-foldout__toggle"], "x": "Материал"}]}
    shaped = reshape({"k": "root", "t": "div", "n": [field, card]})
    inside = shaped["n"][0]["n"]
    assert [kind(child) for child in inside] == ["label", "file"]                     # ◎ движка убран: у старого редактора свой
    head = shaped["n"][1]["n"][0]
    assert kind(head["n"][0]) == "ball" and head["n"][0]["a"]["title"] == "Red.pgmat"
    assert _component("Mesh Renderer") == "MeshRenderer" and _component("Что-то") is None


@built
def test_curves_and_gradients_are_edited_right_here(game):      # noqa: F811
    """Её 14.12 (переезд «Свойств»): кривая и градиент частиц — редакторами старых «Свойств» прямо в новых, без перехода."""
    win = game
    view = view_of(win)
    sparks = presets.create(win.doc, "particles")
    win.doc.select("scene", [sparks])
    part = lambda: win.doc.data["scene"][sparks]["components"]["ParticleSystem"]       # noqa: E731
    made = lambda name: next((made_widget for made_widget in view.made.values() if made_widget.kind in ("ramp", "gradient") and made_widget.title.text() == name), None)  # noqa: E731
    wait(lambda: made("Size Over Life") is not None and made("Colors") is not None, 20000)
    size = made("Size Over Life")
    assert isinstance(size.editor, EDITORS["ramp"]) and size.editor.strip.keys == part()["SizeOverLife"]
    count = win.doc.undo.count()
    size.editor.edited.emit([[0.0, 0.5], [0.5, 1.0], [1.0, 0.0]])
    size.editor.edited.emit([[0.0, 0.5], [0.6, 0.9], [1.0, 0.0]])        # тянут точку: два шага одного движения
    wait(lambda: part()["SizeOverLife"] == [[0.0, 0.5], [0.6, 0.9], [1.0, 0.0]], 20000)
    assert win.doc.undo.count() == count + 1
    colors = made("Colors")
    keys = [[0.0, "#ff0000", 1.0], [1.0, "#0000ff", 0.0]]
    colors.editor.edited.emit(keys)
    wait(lambda: part()["Colors"] == keys, 20000)
    win.doc.patch("x", "scene", sparks, ["components", "ParticleSystem", "SizeOverLife"], [[0.0, 1.0], [1.0, 1.0]])
    wait(lambda: made("Size Over Life").editor.strip.keys == [[0.0, 1.0], [1.0, 1.0]], 20000)       # правка снаружи видна
    assert not errors(win), errors(win)


@built
def test_anchors_are_chosen_right_here(game):                    # noqa: F811
    """Якоря RectTransform — кнопкой-сеткой старых «Свойств» прямо в новых; выбор растягивает элемент."""
    from pg_editor.core import ui_presets
    from pg_editor.widgets.anchor_button import AnchorButton
    win = game
    view = view_of(win)
    image = ui_presets.create(win.doc, "ui_image")
    rect = lambda: win.doc.data["scene"][image]["components"]["RectTransform"]      # noqa: E731
    button = lambda: next((made_widget.widget for made_widget in view.made.values() if made_widget.kind == "anchors"), None)      # noqa: E731
    wait(lambda: button() is not None, 20000)
    assert isinstance(button(), AnchorButton)
    button().chosen.emit("Stretch", "Stretch", False)
    wait(lambda: rect()["AnchorMin"] == [0.0, 0.0] and rect()["AnchorMax"] == [1.0, 1.0], 20000)
    wait(lambda: "Left" in view.texts() and "Bottom" in view.texts(), 20000)       # числа — по новым якорям
    assert not any(made_widget.kind == "drawn" and made_widget.widget.isVisible() for made_widget in view.made.values())
    assert not errors(win), errors(win)


@built
def test_sound_wave_is_shown_right_here(game):                   # noqa: F811
    """Волна звука — виджетом старых «Свойств» прямо в новых: щелчок слушает с места, метки петли отпустили — петля записана."""
    from pathlib import Path
    from pg_editor.core.assets import asset_meta
    from test_sound import make_wave
    win = game
    view = view_of(win)
    home = Path(win.workspace.project)
    heard = []                                                   # без настоящего звука на столе
    win.sound.link.look = lambda path: win.sound.link.looked.emit({"look": str(path), "length": 2.0, "rate": 24000, "channels": 1, "peaks": [.5] * 50})
    win.sound.link.play = lambda path, start=0.0, loop=None: (heard.append((path, start, loop)), win.sound.link.at.emit(start))
    tone = make_wave(home / "Tone.wav")
    win.sound.show_file(str(tone))
    wave = lambda: next((made_widget.widget for made_widget in view.made.values() if made_widget.kind == "wave"), None)      # noqa: E731
    wait(lambda: wave() is not None and len(wave().peaks) == 50, 20000)
    wave().sought.emit(.25)
    wait(lambda: heard and abs(heard[-1][1] - .5) < 1e-3, 20000)       # четверть от двух секунд
    wait(lambda: wave().part > 0, 20000)                          # видно, где играет
    wave().released.emit(.1, .6)
    wait(lambda: asset_meta.read(tone).get("loop_start") == .2 and asset_meta.read(tone).get("loop_end") == 1.2, 20000)
    wait(lambda: wave().loop is not None and abs(wave().loop[1] - .6) < 1e-3, 20000)
    assert not any(made_widget.kind == "drawn" and made_widget.widget.isVisible() for made_widget in view.made.values())
    assert not errors(win), errors(win)


@built
def test_terrain_layers_are_tiles_with_their_color(game):       # noqa: F811
    """Палитра Terrain — плитки с цветом (или картинкой) слоя, выбранная нажата; щелчок выбирает слой."""
    from PyQt6.QtWidgets import QToolButton
    win = game
    view = view_of(win)
    tools = []
    win.inspector.tool_wanted.disconnect()
    win.inspector.tool_wanted.connect(lambda name, values: tools.append((name, dict(values))))
    ground = presets.create(win.doc, "terrain")
    win.doc.select("scene", [ground])
    wait(lambda: view.widget_of("Рисование") is not None, 20000)
    view.widget_of("Рисование").click()
    brushes = lambda: next((made_widget.widget for made_widget in view.made.values() if made_widget.kind == "select" and made_widget.widget.findText("Краска (слои)") >= 0), None)   # noqa: E731
    wait(lambda: brushes() is not None, 20000)
    brushes().activated.emit(brushes().findText("Краска (слои)"))
    tiles = lambda: [made_widget for made_widget in view.made.values() if made_widget.kind == "swatch" and made_widget.widget.isVisibleTo(view)]      # noqa: E731
    wait(lambda: len(tiles()) >= 2, 20000)
    assert all(isinstance(tile.widget, QToolButton) and not tile.widget.icon().isNull() for tile in tiles())
    assert [tile.widget.isChecked() for tile in tiles()].count(True) == 1
    second = next(tile for tile in tiles() if tile.widget.text() == "Слой 2")
    second.widget.click()
    wait(lambda: tools and tools[-1][1].get("Layer") == 2, 20000)
    wait(lambda: next(tile for tile in tiles() if tile.widget.text() == "Слой 2").widget.isChecked(), 20000)
    assert not errors(win), errors(win)


@built
def test_add_component_is_the_old_popup(game):                   # noqa: F811
    """Её 14.12: «Добавить компонент» в новых «Свойствах» — то же окошко, что в старых: группы, значки, поиск, ✓ у добавленных."""
    from pg_editor.widgets.add_component import NAME, AddComponentPopup
    win = game
    view = view_of(win)
    cube = presets.create(win.doc, "cube")
    win.doc.select("scene", [cube])
    parts = lambda: win.doc.data["scene"][cube]["components"]     # noqa: E731
    made = lambda: next((made_widget for made_widget in view.made.values() if made_widget.kind == "add_component"), None)      # noqa: E731
    wait(lambda: made() is not None and "MeshRenderer" in made().owned, 20000)
    made().widget.click()
    popup = made().popup
    assert isinstance(popup, AddComponentPopup)
    assert popup.tree.topLevelItemCount() > 3                    # группы: отрисовка, физика, звук…
    popup.search.setText("rigid")
    leaves = list(popup.leaves())
    assert [leaf.data(0, NAME) for leaf in leaves] == ["RigidBody"] and not leaves[0].icon(0).isNull()
    count = win.doc.undo.count()
    popup._pick(leaves[0])                                        # то же, что Enter
    wait(lambda: "RigidBody" in parts(), 20000)
    assert win.doc.undo.count() == count + 1
    wait(lambda: made() is not None and "RigidBody" in made().owned, 20000)
    made().widget.click()                                         # уже есть — помечен, щелчок не добавляет второй раз
    popup = made().popup
    popup.search.setText("rigid")
    owned = next(popup.leaves())
    assert "✓" in owned.text(0)
    before = dict(parts())
    popup._pick(owned)
    pause(500)
    assert parts() == before
    wait(lambda: "RigidBody" in made().owned, 20000)              # список «что есть» на месте после «показать»
    assert not errors(win), errors(win)


@built
def test_card_menu_is_a_real_menu(game):                         # noqa: F811
    """Её 14.12: «⋮» у карточки — выпадающее меню, как в старых «Свойствах», с теми же пунктами и чертами между группами."""
    win = game
    view = view_of(win)
    cube = presets.create(win.doc, "cube")
    win.doc.select("scene", [cube])
    parts = lambda: list(win.doc.data["scene"][cube]["components"])     # noqa: E731
    menus = lambda: [made_widget for made_widget in view.made.values() if made_widget.kind == "menu" and made_widget.items]      # noqa: E731
    wait(lambda: len(menus()) == len(parts()), 20000)
    build = lambda made: __import__("pg_editor.panels.extensions.widget_refs", fromlist=["CardMenu"]).CardMenu.build(made)   # noqa: E731
    of = lambda name: next(menu for menu in menus() if any(widget.property("pg") and "pg-card-name" in widget.property("pg") and widget.text() == name   # noqa: E731
                                                     for widget in menu.widget.parentWidget().findChildren(type(menu.widget))))
    transform, collider = of("Transform"), of("Collider")
    names = lambda made: ["-" if action.isSeparator() else action.text() for action in build(made).actions()]      # noqa: E731
    assert names(transform) == ["Сбросить", "-", "Скопировать значения", "Вставить значения"]                  # Transform не двигают и не убирают
    assert names(collider) == ["Сбросить", "-", "Выше", "Ниже", "-", "Скопировать значения", "Вставить значения", "-", "Убрать компонент"]
    count = win.doc.undo.count()
    next(action for action in build(collider).actions() if action.text() == "Убрать компонент").trigger()
    wait(lambda: "Collider" not in parts(), 20000)
    assert win.doc.undo.count() == count + 1
    assert not errors(win), errors(win)


@built
def test_right_click_on_card_title_opens_its_menu(game, monkeypatch):     # noqa: F811
    """Её 16.12: «правый клик по Title панели компонента ничего не делает». Теперь — меню карточки, то же, что у «⋮»."""
    from PyQt6.QtCore import QPoint
    from PyQt6.QtGui import QContextMenuEvent
    from PyQt6.QtWidgets import QApplication, QMenu, QPushButton
    win = game
    win.resize(1500, 900)
    win.show()
    view = view_of(win)
    cube = presets.create(win.doc, "cube")
    win.doc.select("scene", [cube])
    parts = lambda: list(win.doc.data["scene"][cube]["components"])     # noqa: E731
    wait(lambda: len([made_widget for made_widget in view.made.values() if made_widget.kind == "menu" and made_widget.items]) == len(parts()), 20000)
    seen = []
    pick = [""]

    def choose(menu, _where):                # вместо человека у меню: запомнить пункты и выбрать нужный
        seen.append(["-" if action.isSeparator() else action.text() for action in menu.actions()])
        chosen = next((action for action in menu.actions() if action.text() == pick[0]), None)
        if chosen is not None:
            chosen.trigger()
    monkeypatch.setattr(QMenu, "exec", choose)

    def right_click(widget):
        where = QPoint(widget.width() // 2, widget.height() // 2)
        QApplication.sendEvent(widget, QContextMenuEvent(QContextMenuEvent.Reason.Mouse, where, widget.mapToGlobal(where)))

    name = lambda text: next(widget for widget in view.findChildren(QPushButton) if "pg-card-name" in (widget.property("pg") or "") and widget.text() == text)   # noqa: E731
    right_click(name("Collider"))                                 # по имени компонента
    assert seen[-1] == ["Сбросить", "-", "Выше", "Ниже", "-", "Скопировать значения", "Вставить значения", "-", "Убрать компонент"]
    right_click(name("Transform").parentWidget())                 # по самой шапке, мимо имени: меню своей карточки
    assert seen[-1] == ["Сбросить", "-", "Скопировать значения", "Вставить значения"]
    assert "Collider" in parts()                                  # меню без выбора ничего не делает
    count = win.doc.undo.count()
    pick[0] = "Убрать компонент"
    right_click(name("Collider"))
    wait(lambda: "Collider" not in parts(), 20000)
    assert win.doc.undo.count() == count + 1
    assert not errors(win), errors(win)


@built
def test_scripts_broken_note_like_the_old_properties(game):      # noqa: F811
    """Скрипты проекта не собрались — плашка над компонентами объекта со скриптом; собрались — плашки нет."""
    from pg_editor.core import component_ops, schema
    win = game
    view = view_of(win)
    note = "Скрипты не собрались"
    seen = lambda: any(note in text for text in view.texts())     # noqa: E731
    schema.set_project_components({"Bonus": {"Amount": {"kind": "int", "default": 2}}})
    try:
        win.extensions.send_schema()
        hero, plain = presets.create(win.doc, "empty"), presets.create(win.doc, "cube")
        component_ops.add(win.doc, [hero], "Bonus")
        win.doc.select("scene", [hero])
        wait(lambda: "Bonus" in view.texts(), 20000)
        assert not seen()
        schema.SCRIPTS["broken"] = True
        win.play.builder.failed.emit()
        wait(seen, 20000)
        win.doc.select("scene", [plain])                         # у куба скриптов нет — плашка не нужна
        wait(lambda: "Collider" in view.texts(), 20000)
        assert not seen()
        win.doc.select("scene", [hero])
        wait(seen, 20000)
        schema.SCRIPTS["broken"] = False
        win.extensions.note_selection()
        wait(lambda: not seen() and "Bonus" in view.texts(), 20000)
    finally:
        schema.SCRIPTS["broken"] = False
        schema.set_project_components({})


@built
def test_material_shader_is_one_searchable_list(game):          # noqa: F811
    """Шейдер материала — одним списком с поиском: встроенные и шейдеры проекта вместе, как в старых «Свойствах»."""
    from pathlib import Path
    from pg_editor.widgets.search_combo import SearchCombo
    win = game
    view = view_of(win)
    home = Path(win.workspace.project)
    (home / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    (home / "Glow.pgshader").write_text("{}")
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    win.doc.select("scene", [cube])
    red = lambda: win.doc.data["materials"]["Red.pgmat"]          # noqa: E731
    box = lambda: view.widget_of("Shader", "search_select")       # noqa: E731
    wait(lambda: box() is not None and box().count() > 3, 20000)
    assert isinstance(box(), SearchCombo) and view.widget_of("Style") is None      # Style — строка того же списка
    names = [box().itemText(index) for index in range(box().count())]
    assert "Lit  (встроенный)" in names and "Toon  (встроенный)" in names and "Glow" in names
    assert box().currentText() == "Lit  (встроенный)"
    box().picked.emit(names.index("Glow"))
    wait(lambda: red().get("Shader") == "Glow.pgshader", 20000)
    count = win.doc.undo.count()
    box().picked.emit(names.index("Toon  (встроенный)"))
    wait(lambda: red().get("Shader") == "" and red().get("Style") == "Toon", 20000)
    assert win.doc.undo.count() == count + 1                     # два поля — одна отмена
    wait(lambda: box().currentText() == "Toon  (встроенный)", 20000)
    assert not errors(win), errors(win)


@built
def test_another_inspector_is_new_and_keeps_its_own_lock(game):  # noqa: F811
    """«Ещё одни „Свойства“» — тоже новые: закреплены на выделенном, главное окно идёт за выделением дальше."""
    win = game
    main = view_of(win)
    lamp, cube = presets.create(win.doc, "lamp"), presets.create(win.doc, "cube")
    win.doc.select("scene", [lamp])
    wait(lambda: "Light" in main.texts(), 20000)
    name = win.search.new_inspector()                            # ещё один вид того же окна на C#
    assert name in win.extensions.windows.pins
    extra = win.extensions.windows.views[name]
    assert isinstance(extra, WidgetView) and extra is not main
    wait(lambda: "Light" in extra.texts(), 20000)
    win.doc.select("scene", [cube])
    wait(lambda: "Collider" in main.texts() and "Light" not in main.texts(), 20000)
    pause(500)
    assert "Light" in extra.texts() and "Collider" not in extra.texts()        # своё окно осталось на лампе
    field = extra.widget_of("Intensity", "float")
    field.edited.emit(3.5)                                       # правка из закреплённого окна идёт лампе
    wait(lambda: win.doc.data["scene"][lamp]["components"]["Light"]["Intensity"] == 3.5, 20000)
    lock = next(made_widget.widget for made_widget in extra.made.values() if made_widget.kind == "button" and made_widget.widget.text() == "🔒")
    lock.click()                                                 # отпустили замок — идёт за выделением
    wait(lambda: "Collider" in extra.texts(), 20000)
    assert win.inspector.locked is None                          # замок главного окна не трогали
    win.extensions.windows.docks[name].close()
    wait(lambda: name not in win.extensions.windows.pins, 20000)
    assert not errors(win), errors(win)


@built
def test_pictures_are_shown_texture_preview_and_brushes(game):   # noqa: F811
    """Её 14.12: «в новых свойствах у параметров текстуры нет превью» — мост не знал элемент-картинку. И кисти Terrain были пустыми кнопками."""
    import os
    from pathlib import Path
    from PyQt6.QtGui import QColor, QImage
    win = game
    view = view_of(win)
    folder = Path(win.workspace.project) / "Textures"
    folder.mkdir(exist_ok=True)
    wide = QImage(512, 256, QImage.Format.Format_ARGB32)
    wide.fill(QColor("#ff0000"))
    wide.save(str(folder / "wide.png"))
    win.assets.open_settings(folder / "wide.png")
    picture = lambda: next((made_widget.widget for made_widget in view.made.values() if made_widget.kind == "image"), None)      # noqa: E731
    wait(lambda: picture() is not None and not picture().pixmap().isNull(), 20000)
    shown = picture().pixmap()
    assert (shown.width(), shown.height()) == (256, 128)          # вписана в 256, пропорции целы
    assert shown.toImage().pixelColor(100, 60).name() == "#ff0000"
    assert any("512 × 256" in text for text in view.texts())      # строка о размере — под картинкой
    if os.environ.get("PG_SHOT"):                                 # снимок «как видит она»: PG_SHOT=файл.png
        dock = win.docks["inspector"]
        dock.setFloating(True)
        dock.resize(460, 700)
        dock.show()
        pause(500)
        dock.grab().save(os.environ["PG_SHOT"])
    ground = presets.create(win.doc, "terrain")
    win.doc.select("scene", [ground])
    wait(lambda: view.widget_of("Рисование") is not None, 20000)
    view.widget_of("Рисование").click()
    brushes = lambda: [made_widget.widget for made_widget in view.made.values() if made_widget.kind == "button" and made_widget.picture and made_widget.widget.isVisibleTo(view)]   # noqa: E731
    wait(lambda: len(brushes()) >= 2, 20000)
    assert all(not brush.icon().isNull() for brush in brushes())
    assert [brush.isChecked() for brush in brushes()].count(True) == 1    # выбранная форма кисти нажата
    assert not errors(win), errors(win)


@built
def test_list_rows_stack_their_fields(game):                     # noqa: F811
    """Её 14.12: «в Terrain накрылся Paint Rules, всё в ширину ушло и не поместилось и сузилось». Строка списка (правило
    раскраски) — столбцом: поля друг под другом на всю ширину, а не все в одну строку."""
    import os
    win = game
    view = view_of(win)
    dock = win.docks["inspector"]
    dock.setFloating(True)
    dock.resize(460, 1500)
    dock.show()
    ground = presets.create(win.doc, "terrain")
    win.doc.patch("x", "scene", ground, ["components", "Terrain", "Rules"],
                  [{"Layer": 3, "MinHeight": -1000.0, "MaxHeight": 1000.0, "MinSlope": 35.0, "MaxSlope": 90.0, "Blend": 5.0}])
    win.doc.select("scene", [ground])
    wait(lambda: view.widget_of("Настройки") is not None, 20000)
    view.widget_of("Настройки").click()
    wait(lambda: view.widget_of("Min Height", "float") is not None and view.widget_of("Min Slope", "float") is not None, 20000)
    pause(400)
    fields = [view.widget_of(name, "float") for name in ("Min Height", "Max Height", "Min Slope")]
    places = [field.mapTo(view, field.rect().topLeft()) for field in fields]
    assert places[0].y() < places[1].y() < places[2].y(), places          # друг под другом
    assert len({place.x() for place in places}) == 1, places                       # в один столбец
    assert all(field.width() > 150 for field in fields), [field.width() for field in fields]      # и не сжаты
    if os.environ.get("PG_SHOT"):
        dock.grab().save(os.environ["PG_SHOT"])
    assert not errors(win), errors(win)


@built
def test_object_link_is_chosen_cleared_and_shown_by_name(game):      # noqa: F811
    """Её 15.12: поле-ссылка на объект в новых «Свойствах» писало «Объект удалён» и не сохраняло выбор: редактору Qt нужен
    номер объекта, а окно на C# присылало строку списка «Имя  #номер»."""
    from pg_editor.core import component_ops
    from pg_editor.widgets.reference_fields import EntityEditor
    win = game
    view = view_of(win)
    lamp, cube = presets.create(win.doc, "empty"), presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["name"], "Pony")
    component_ops.add(win.doc, [lamp], "AimIK")
    win.doc.select("scene", [lamp])
    wait(lambda: view.widget_of("Target") is not None, 20000)
    target = lambda: win.doc.data["scene"][lamp]["components"]["AimIK"]["Target"]     # noqa: E731
    field = view.widget_of("Target", "entity")
    assert isinstance(field, EntityEditor)
    assert field.value == "" and "удал" not in field.button.text()          # никто не выбран — это не «Объект удалён»
    count = win.doc.undo.count()
    field.edited.emit(cube)                                                 # выбрали в окне с поиском
    wait(lambda: target() == cube, 20000)
    assert win.doc.undo.count() == count + 1
    wait(lambda: view.widget_of("Target", "entity").value == cube, 20000)
    assert view.widget_of("Target", "entity").button.text() == "Pony"       # показано имя объекта
    view.widget_of("Target", "entity").edited.emit("")                      # очистили ссылку
    wait(lambda: target() == "", 20000)
    win.doc.patch("x", "scene", lamp, ["components", "AimIK", "Target"], "нет-такого")
    wait(lambda: "удал" in view.widget_of("Target", "entity").button.text(), 20000)       # а вот удалённый объект — «Объект удалён»
    assert not errors(win), errors(win)


@built
def test_material_balls_keep_their_size(game):                 # noqa: F811
    """Её снимок 15.12 («Баг Mesh Renderer»): шарики материалов стали по 256 точек — их показывал тот же виджет, что превью
    текстуры. У шарика свой размер: 34 в строке поля, 72 в карточке материала; превью текстуры — по-прежнему 256."""
    from pathlib import Path
    win = game
    view = view_of(win)
    (Path(win.workspace.project) / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    win.doc.select("scene", [cube])
    balls = lambda: [made_widget.widget for made_widget in view.made.values() if made_widget.kind == "image" and made_widget.widget.pixmap() and not made_widget.widget.pixmap().isNull()]   # noqa: E731
    wait(lambda: len(balls()) == 2, 20000)                       # в строке Material и в карточке материала
    sizes = sorted((ball.width(), ball.height(), ball.pixmap().width()) for ball in balls())
    assert sizes == [(34, 34, 34), (72, 72, 72)], sizes


@blender
@built
def test_model_page_has_its_materials_and_extract(game, painted_glb):       # noqa: F811
    """Страница модели в самих «Свойствах» (ModelMaterials на C#): строка на материал модели и «Достать материалы» —
    то, что было у старых «Свойств». Кнопку нажимаем в окне, в его вкладке."""
    import shutil
    from pathlib import Path
    from PyQt6.QtWidgets import QPushButton
    from pg_editor.kit import tr
    win = game
    main = view_of(win)
    assert not win.docks["inspector"].isFloating()
    home = Path(win.workspace.project)
    (home / "Models").mkdir(exist_ok=True)
    shutil.copy(painted_glb, home / "Models/Pony.glb")
    win.assets.open_settings(home / "Models/Pony.glb")
    extract = str(tr("model.extract"))
    wait(lambda: isinstance(main.widget_of(extract), QPushButton), 30000)
    assert str(tr("model.remap")) in main.texts() and {"Body", "Skin"} <= set(main.texts())
    win.doc.patch("x", "models", "Models/Pony.glb", ["Materials"], {})            # как модель без достанных материалов
    count = win.doc.undo.count()
    main.widget_of(extract).click()
    links = lambda: win.doc.data["models"]["Models/Pony.glb"]["Materials"]      # noqa: E731
    wait(lambda: len(links()) == 2, 30000)
    assert all((home / file).exists() for file in links().values()) and win.doc.undo.count() == count + 1
    assert not errors(win), errors(win)
