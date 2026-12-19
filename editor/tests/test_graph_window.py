"""Окно графа на C# (engine/src/PG.Editor/Graphs) — в своей вкладке, мышью и клавишами, как им пользуется она:
каждое действие хотя бы раз. Правила проводов и файлы графов — test_editor.py, test_shaders.py, test_vfx.py, test_logic.py."""
from pathlib import Path

import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from graph_hands import MIDDLE, GraphHands
from test_engine import built, wait
from test_play import errors, game, pause                        # noqa: F401

CTRL = Qt.KeyboardModifier.ControlModifier


@pytest.fixture
def shader(game):                                                # noqa: F811
    """Новый шейдер, открытый на вкладке Shader Graph: узлы Color и Surface и провод между ними."""
    win = game
    win.resize(1700, 950)
    win.show()
    home = Path(win.workspace.project)
    win.shaders.new(home)
    win.shaders.open(next(home.glob("*.pgshader")))
    hands = GraphHands(win, "shader")
    wait(lambda: "Surface" in hands.texts(), 30000)
    pause(500)
    assert win.tabs.currentWidget() is win.shader_page.host      # окно — в своей вкладке, не отдельным окном
    return hands


def wires(hands):
    return [(link["from"], link["to"]) for link in hands.win.doc.data["shader"].values() if link["type"] == "link"]


@built
def test_nodes_are_dragged_and_wired_by_mouse(shader):
    hands, doc = shader, shader.win.doc
    surface, color = hands.id_of("Surface"), hands.id_of("Color")
    before, count = hands.node(color), doc.undo.count()
    start = hands.title_at(color)
    hands.drag(start, start + QPointF(-120, 60))                 # узел за заголовок
    wait(lambda: hands.node(color)["x"] == before["x"] - 120, 20000)
    assert hands.node(color)["y"] == before["y"] + 60 and doc.undo.count() == count + 1         # места — целыми числами
    assert doc.selection["shader"] == [color] and hands.win.inspector.section == "shader"       # щёлкнутый узел — в «Свойствах»
    pause(300)
    places = {node_key: (node["x"], node["y"]) for node_key, node in hands.link.nodes().items()}
    hands.drag(hands.port_at(color, "RGB", False), hands.port_at(surface, "Emission", True))    # провод: от выхода ко входу
    wait(lambda: ([color, "RGB"], [surface, "Emission"]) in wires(hands), 20000)
    assert {node_key: (node["x"], node["y"]) for node_key, node in hands.link.nodes().items()} == places               # тянем провод — узел стоит на месте
    hands.drag(hands.port_at(surface, "Normal", True), hands.port_at(color, "RGB", False))      # и от входа к выходу
    wait(lambda: ([color, "RGB"], [surface, "Normal"]) in wires(hands), 20000)
    assert not errors(hands.win), errors(hands.win)


@built
def test_node_search_by_right_click_space_button_and_dropped_wire(shader):
    hands = shader
    kinds = lambda: [node["type"] for node in hands.link.nodes().values()]         # noqa: E731
    opened = lambda: "Math" in hands.texts()                                 # noqa: E731  категория в списке — окошко поиска открыто
    hands.right_click(QPointF(900, 300))                         # правая кнопка по пустому месту
    wait(opened, 20000)
    QTest.keyClicks(hands.view, "add")
    wait(lambda: "Add   " in "".join(hands.texts()) and "Noise   шум, облака" not in hands.texts(), 20000)
    pause(400)
    hands.click(hands.middle_of(next(text for text in hands.texts() if text.startswith("Add "))))        # выбрали щелчком по строке
    wait(lambda: kinds()[-1] == "Add" and not opened(), 20000)
    hands.move(QPointF(500, 320), Qt.MouseButton.NoButton)
    hands.view.setFocus()
    QTest.keyClick(hands.view, Qt.Key.Key_Space)                 # пробел — поиск у мыши
    wait(opened, 20000)
    QTest.keyClick(hands.view, Qt.Key.Key_Escape)                # Escape закрывает
    wait(lambda: not opened(), 20000)
    box = hands.box_of(next(text for text in hands.texts() if "Узел" in text))
    hands.click(QPointF(box[0] + box[2] / 2, box[1] + box[3] / 2))          # кнопка «＋ Узел»
    wait(opened, 20000)
    hands.click(QPointF(hands.view.width() - 30, hands.view.height() - 30))     # щелчок мимо закрывает: окошко поиска — у левого края
    wait(lambda: not opened(), 20000)
    surface = hands.id_of("Surface")
    hands.drag(hands.port_at(surface, "Roughness", True), QPointF(300, 400))        # провод отпустили в пустоте
    wait(lambda: any(text.startswith("Float") for text in hands.texts()), 20000)
    assert "Surface   поверхность, выход" not in hands.texts()   # только узлы, к которым этот провод подойдёт
    QTest.keyClicks(hands.view, "float")                         # печатать можно сразу, без щелчка по строке поиска
    wait(lambda: "float" in hands.texts(), 20000)
    QTest.keyClick(hands.view, Qt.Key.Key_Return)
    wait(lambda: kinds()[-1] == "Float", 20000)
    new = hands.id_of("Float")
    assert ([new, "Value"], [surface, "Roughness"]) in wires(hands)          # и он сразу подключён
    assert not errors(hands.win), errors(hands.win)


@built
def test_selection_view_frame_and_previews(shader):
    hands, doc = shader, shader.win.doc
    surface, color = hands.id_of("Surface"), hands.id_of("Color")
    hands.drag(QPointF(20, 80), QPointF(1180, 470))              # рамка выделения по пустому месту
    wait(lambda: len(doc.selection["shader"]) == 3, 20000)       # два узла и провод
    hands.click(QPointF(40, 440))                                # щелчок по пустому — ничего не выделено
    wait(lambda: doc.selection["shader"] == [], 20000)
    pause(300)
    hands.click((hands.port_at(color, "RGB", False) + hands.port_at(surface, "Color", True)) / 2)      # по проводу
    wait(lambda: [doc.data["shader"][entity_id]["type"] for entity_id in doc.selection["shader"]] == ["link"], 20000)
    hands.click(hands.title_at(color))
    hands.click(hands.title_at(surface), CTRL)                   # Ctrl — добавить к выделенному
    wait(lambda: set(doc.selection["shader"]) == {color, surface}, 20000)
    pause(300)
    zoom, pan_x, _pan_y = hands.view_of_field()
    hands.wheel(QPointF(600, 250), -2)                           # колесо — мельче: вся рамка поместится во вкладке
    wait(lambda: hands.view_of_field()[0] == pytest.approx(zoom / 1.15 ** 2, rel=.01), 20000)
    now = hands.view_of_field()
    hands.drag(QPointF(600, 250), QPointF(650, 220), MIDDLE)     # средняя кнопка — двигать вид
    wait(lambda: hands.view_of_field()[1] == pytest.approx(now[1] + 50, abs=1), 20000)
    hands.view.setFocus()
    QTest.keyClick(hands.view, Qt.Key.Key_C)                     # C — рамка-комментарий вокруг выделенного
    wait(lambda: "Comment" in [node["type"] for node in hands.link.nodes().values()], 20000)
    frame = hands.id_of("Comment")
    wait(lambda: doc.selection["shader"] == [frame], 20000)
    pause(400)
    shown, at_color = hands.node(frame), hands.node(color)
    grip = hands.at(shown["x"] + shown["width"] - 6, shown["y"] + shown["height"] - 6)
    hands.drag(grip, grip + QPointF(40, 30))                     # за нижний правый угол — размер
    zoom = hands.view_of_field()[0]
    wait(lambda: hands.node(frame)["width"] == pytest.approx(shown["width"] - 6 + 40 / zoom, abs=2), 20000)     # угол идёт за мышью
    pause(300)
    head = hands.at(shown["x"] + 60, shown["y"] + 14)
    hands.drag(head, head + QPointF(-30, 20))                    # рамку тянут — узлы внутри едут с ней
    wait(lambda: hands.node(color)["x"] == pytest.approx(at_color["x"] - 30 / zoom, abs=1), 20000)
    assert hands.node(frame)["x"] == pytest.approx(shown["x"] - 30 / zoom, abs=1)
    assert len(hands.link.previews.pictures) == 2
    hands.click(hands.middle_of("✓"))                            # галочка «Превью»
    wait(lambda: not hands.link.previews.pictures, 20000)
    assert not errors(hands.win), errors(hands.win)
