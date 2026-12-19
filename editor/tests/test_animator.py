"""Контроллеры анимаций и окно «Аниматор» (оно на C#: engine/src/PG.Editor/Animators). Правила контроллера и команды окна —
без движка; само окно мышью в своей вкладке — тесты с @built в конце. Части окна по отдельности — AnimatorTests.cs."""
import json
from pathlib import Path
import shutil

import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from pg_editor.core.anim import controller as animation_controller          # старый вид файла: игра читает и его
from pg_editor.core.assets import controller_files
from pg_editor.core.unity import unity_controller
from animator_hands import AnimatorHands, Menus
from helpers import run
from test_animation import blender, pole, red_width              # noqa: F401
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401

UNITY = """%YAML 1.1
--- !u!1102 &11
AnimatorState:
  m_Name: Idle
  m_Speed: 1
  m_Transitions:
  - {fileID: 31}
  m_Motion: {fileID: 7400000, guid: aaa, type: 2}
--- !u!1102 &12
AnimatorState:
  m_Name: Run
  m_Speed: 2
  m_Transitions:
  - {fileID: 32}
  m_Motion: {fileID: 41}
--- !u!1102 &13
AnimatorState:
  m_Name: Fly
  m_StateMachineBehaviours:
  - {fileID: 51}
  m_Transitions:
  - {fileID: 33}
  m_Motion: {fileID: 7400000, guid: zzz, type: 2}
--- !u!1101 &31
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 3
    m_ConditionEvent: Fly Direction
    m_EventTreshold: 0.5
  - m_ConditionMode: 2
    m_ConditionEvent: Ground
    m_EventTreshold: 0
  m_DstStateMachine: {fileID: 0}
  m_DstState: {fileID: 12}
  m_TransitionDuration: 0.1
  m_ExitTime: 0.9
  m_HasExitTime: 0
  m_HasFixedDuration: 1
  m_CanTransitionToSelf: 1
--- !u!1101 &32
AnimatorStateTransition:
  m_Conditions: []
  m_DstStateMachine: {fileID: 22}
  m_DstState: {fileID: 0}
  m_TransitionDuration: 0.25
  m_ExitTime: 0.8
  m_HasExitTime: 1
  m_HasFixedDuration: 0
--- !u!1101 &33
AnimatorStateTransition:
  m_Conditions: []
  m_DstStateMachine: {fileID: 0}
  m_DstState: {fileID: 0}
  m_IsExit: 1
  m_HasExitTime: 1
--- !u!1109 &34
AnimatorTransition:
  m_Conditions: []
  m_DstStateMachine: {fileID: 0}
  m_DstState: {fileID: 13}
--- !u!1109 &35
AnimatorTransition:
  m_Conditions: []
  m_DstStateMachine: {fileID: 0}
  m_DstState: {fileID: 12}
--- !u!114 &51
MonoBehaviour:
  m_Script: {fileID: 11500000, guid: c5, type: 3}
  m_EditorClassIdentifier: Assembly-CSharp::HitBox
  _name: Spear
  _min: 0.15
  _on: 1
  _skip: {fileID: 0}
--- !u!206 &41
BlendTree:
  m_Name: Blend Tree
  m_Childs:
  - serializedVersion: 2
    m_Motion: {fileID: 7400000, guid: aaa, type: 2}
    m_Threshold: 0
    m_TimeScale: 1
  - serializedVersion: 2
    m_Motion: {fileID: 7400000, guid: bbb, type: 2}
    m_Threshold: 1
    m_TimeScale: 2.5
  m_BlendParameter: Fly Direction
  m_BlendType: 0
--- !u!1107 &21
AnimatorStateMachine:
  m_Name: Base Layer
  m_ChildStates:
  - serializedVersion: 1
    m_State: {fileID: 12}
    m_Position: {x: 30, y: -40.5, z: 0}
  - serializedVersion: 1
    m_State: {fileID: 11}
    m_Position: {x: 0, y: 0, z: 0}
  m_ChildStateMachines:
  - serializedVersion: 1
    m_StateMachine: {fileID: 22}
    m_Position: {x: 500, y: 0, z: 0}
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_StateMachineTransitions:
  - first: {fileID: 22}
    second:
    - {fileID: 35}
  m_DefaultState: {fileID: 11}
--- !u!1107 &22
AnimatorStateMachine:
  m_Name: Air
  m_ChildStates:
  - serializedVersion: 1
    m_State: {fileID: 13}
    m_Position: {x: 0, y: 0, z: 0}
  m_ChildStateMachines: []
  m_AnyStateTransitions: []
  m_EntryTransitions:
  - {fileID: 34}
  m_StateMachineTransitions: {}
  m_DefaultState: {fileID: 13}
--- !u!91 &9100000
AnimatorController:
  m_Name: Test
  m_AnimatorParameters:
  - m_Name: Fly Direction
    m_Type: 1
    m_DefaultFloat: 0.25
    m_Controller: {fileID: 9100000}
  - m_Name: Ground
    m_Type: 4
    m_DefaultBool: 1
    m_Controller: {fileID: 9100000}
  - m_Name: Hit
    m_Type: 9
    m_Controller: {fileID: 9100000}
  m_AnimatorLayers:
  - serializedVersion: 5
    m_Name: Base Layer
    m_StateMachine: {fileID: 21}
    m_Mask: {fileID: 0}
    m_DefaultWeight: 0
"""


@pytest.fixture
def unity(tmp_path):
    (tmp_path / "Animations").mkdir(exist_ok=True)
    (tmp_path / "Animations/T.controller").write_text(UNITY)
    for guid, name in (("aaa", "Stand"), ("bbb", "Run Fast")):
        (tmp_path / f"Animations/{name}.anim").write_text("")
        (tmp_path / f"Animations/{name}.anim.meta").write_text(f"fileFormatVersion: 2\nguid: {guid}\n")
    return tmp_path / "Animations/T.controller"


def test_unity_controller_is_converted(unity, tmp_path):
    controller, lost = unity_controller.convert(unity, tmp_path)
    assert [(parameter["name"], parameter["type"], parameter["default"]) for parameter in controller["parameters"]] == [("Fly Direction", "Float", .25), ("Ground", "Bool", 1), ("Hit", "Trigger", 0)]
    base = controller["layers"][0]
    names = {state["name"]: state for state in base["states"].values()}
    assert set(names) == {"Idle", "Run", "Fly"} and base["groups"]["22"]["name"] == "Air" and names["Fly"]["group"] == "22" and base["groups"]["22"]["x"] == 500 and base["states"][base["default"]]["name"] == "Idle"
    assert names["Run"]["blend"] == "Fly Direction" and [(motion["clip"], motion["threshold"], motion["speed"]) for motion in names["Run"]["motions"]] == [
        ("Animations/Stand.anim", 0, 1), ("Animations/Run Fast.anim", 1, 2.5)]
    assert names["Run"]["y"] == -40.5 and names["Run"]["speed"] == 2
    links = {tuple((base["states"].get(transition[end_name]) or base["groups"].get(transition[end_name]) or {"name": transition[end_name]})["name"] for end_name in ("from", "to")): transition for transition in base["transitions"]}
    assert set(links) == {("Idle", "Run"), ("Run", "Air"), ("Fly", "exit"), ("entry:22", "Fly"), ("Air", "Run")}
    assert names["Fly"]["behaviours"] == [{"type": "HitBox", "values": {"_name": "Spear", "_min": .15, "_on": 1}}]
    assert links["Idle", "Run"]["conditions"] == [{"parameter": "Fly Direction", "mode": "Greater", "value": .5}, {"parameter": "Ground", "mode": "IfNot", "value": 0}]
    assert links["Idle", "Run"]["toSelf"] and not links["Run", "Air"]["toSelf"]        # Can Transition To Self
    assert links["Idle", "Run"]["exitTime"] is None and links["Run", "Air"]["exitTime"] == .8 and not links["Run", "Air"]["fixed"]
    assert lost == {"1 clips"}                                   # zzz в проекте нет


def test_unity_tree_of_two_parameters(unity, tmp_path):
    text = UNITY.replace("m_BlendType: 0", "m_BlendParameterY: Hit\n  m_BlendType: 3").replace("m_Threshold: 1\n", "m_Threshold: 1\n    m_Position: {x: -0.5, y: 2}\n")
    unity.write_text(text)
    controller, lost = unity_controller.convert(unity, tmp_path)
    run = next(state for state in controller["layers"][0]["states"].values() if state["name"] == "Run")
    assert (run["tree"], run["blend"], run["blendY"]) == ("Cartesian", "Fly Direction", "Hit") and [(motion["x"], motion["y"]) for motion in run["motions"]] == [(0, 0), (-.5, 2)]
    assert lost == {"1 clips"}


@pytest.mark.parametrize("text", ["", "мусор", "--- !u!91 &1\nAnimatorController:\n"])
def test_not_a_controller(tmp_path, text):
    (tmp_path / "a.controller").write_text(text)
    try:
        controller, _lost = unity_controller.convert(tmp_path / "a.controller", tmp_path)
        assert controller["layers"]
    except ValueError:
        assert "91" not in text


@pytest.mark.parametrize("raw", ["[]", "{", '{"parameters": 5}', '{"parameters": [], "layers": [5]}', '{"kind": "AnimatorGraph", "nodes": 5}'])
def test_broken_controller_is_refused(tmp_path, raw):
    (tmp_path / "a.pgcontroller").write_text(raw)
    with pytest.raises(ValueError):
        controller_files.load(tmp_path / "a.pgcontroller")


def test_old_controller_opens_as_a_graph(tmp_path):
    """Старый файл (до 20.12) читается графом «Аниматор»: состояния, группа со своими Entry, Any State и Exit, переходы.
    Переход из Any State — у верхнего Any State слоя."""
    old = {"parameters": [{"name": "Speed", "type": "Float", "default": 0}], "layers": [{"name": "Base Layer", "weight": 1, "mask": None, "default": "a",
           "states": {"a": {"name": "A", "x": 0, "y": 0, "motions": [{"clip": "Animations/A.anim"}], "group": ""},
                      "b": {"name": "B", "x": 300, "y": 0, "motions": [], "group": "g"}},
           "groups": {"g": {"name": "G", "x": 300, "y": 200, "parent": "", "default": "b", "behaviours": []}},
           "transitions": [{"id": "t", "from": "a", "to": "g", "conditions": [{"parameter": "Speed", "mode": "Greater", "value": .5}], "exitTime": None},
                           {"id": "u", "from": "any", "to": "a", "conditions": []}]}]}
    (tmp_path / "a.pgcontroller").write_text(json.dumps(old))
    records = controller_files.load(tmp_path / "a.pgcontroller")
    kinds = sorted(record["type"] for record in records.values())
    assert kinds == ["@graph", "@layer", "AnyState", "AnyState", "Entry", "Entry", "Exit", "Exit", "Group", "State", "State", "link", "link"]
    assert {record.get("group", "") for record in records.values() if record["type"] == "AnyState"} == {"", "g"}
    assert records[records["u"]["from"][0]].get("group", "") == ""
    assert records["b"]["group"] == "g" and records["t"]["values"]["Conditions"] == [{"Parameter": "Speed", "Mode": "Greater", "Value": .5}]
    layer_record = next(record for record in records.values() if record["type"] == "@layer")
    assert layer_record["values"]["Default"] == "a" and records["g"]["values"]["Default"] == "b"
    assert controller_files.as_file(records)["kind"] == "AnimatorGraph"


# --- окно ---------------------------------------------------------------------------------------
@pytest.fixture
def window(game, tmp_path):                                      # noqa: F811
    game.animators.new_controller()
    game.tabs.setCurrentWidget(game.animator.host)
    return game


def records(win):
    """Узлы и провода открытого слоя."""
    return win.animator.records()


def of_type(win, kind):
    return [record_key for record_key, record in records(win).items() if record["type"] == kind]


def values(win, key):
    return records(win)[key]["values"]


def layer_values(win):
    return win.animator.layer_record()["values"]


def wires(win):
    """Переходы открытого слоя: [(начало, конец, id)]."""
    return [(record["from"][0], record["to"][0], key) for key, record in records(win).items() if record["type"] == "link"]


def fixed(win, kind, group=""):
    """Entry, Any State или Exit открытого уровня."""
    return next(key for key in of_type(win, kind) if records(win)[key].get("group", "") == group)


def connect(win, start, end):
    return run(win, "animator_arrow", start=start, end=end)


def test_mask_is_set_by_the_window_command(window):
    layer = run(window, "animator_layers", do="add")
    run(window, "animator_layers", do="mask", layer=layer, value=["Neck", "Head"])
    assert window.animator.mask(layer) == ["Head", "Neck"]
    assert run(window, "animator_bones", layer=layer) == {"bones": [], "mask": ["Head", "Neck"]}        # модели с контроллером в сцене нет
    assert window.animator.panels()["layers"][1] == {"id": layer, "name": "Layer 2", "weight": 1.0, "masked": True}
    run(window, "animator_layers", do="mask", layer=layer, value=None)
    assert window.animator.mask(layer) is None
    window.animator.set_mask(layer, ["Leg"])
    assert window.animator.mask(layer) == ["Leg"]


def shown(window):
    """Плашки и стрелки, которые показывает окно: ({id}, {(начало, конец)})."""
    state = window.animator.panels()
    return {node["id"] for node in state["nodes"]}, {(arrow["from"], arrow["to"]) for arrow in state["arrows"]}


def test_states_arrows_and_undo(window, tmp_path):
    first_state = run(window, "animator_add_state", x=0, y=0)
    second_state = run(window, "animator_add_state", x=300, y=0, clip="Animations/Run.anim")
    assert of_type(window, "State") == [first_state, second_state]
    assert layer_values(window)["Default"] == first_state and values(window, second_state)["Name"] == "Run"
    assert values(window, second_state)["Motions"][0]["Clip"] == "Animations/Run.anim"
    transition_key = connect(window, first_state, second_state)
    assert [(start, end) for start, end, _key in wires(window)] == [(first_state, second_state)]
    assert values(window, transition_key)["HasExitTime"]                      # из состояния — ждёт конца клипа
    assert connect(window, first_state, first_state) == ""                    # в себя — нельзя
    entry, anyone, exit_box = fixed(window, "Entry"), fixed(window, "AnyState"), fixed(window, "Exit")
    assert connect(window, first_state, entry) == "" and connect(window, entry, exit_box) == ""
    assert shown(window) == ({first_state, second_state, entry, anyone, exit_box}, {(first_state, second_state)})
    first = {node["id"]: node["first"] for node in window.animator.panels()["nodes"]}
    assert first[first_state] and not first[second_state]
    run(window, "animator_default", key=second_state)
    assert layer_values(window)["Default"] == second_state
    window.doc.undo.undo()
    run(window, "graph_select", section="animator", ids=[transition_key])
    side = window.animator.panels()["side"]
    assert side["kind"] == "transition" and side["items"][0]["title"] == "Состояние  →  Run" and side["items"][0]["timing"]
    run(window, "graph_move", section="animator", places={second_state: [320, 40]})
    assert (records(window)[second_state]["x"], records(window)[second_state]["y"]) == (320, 40)
    run(window, "graph_select", section="animator", ids=[entry, first_state])
    assert window.doc.selection["animator"] == [first_state]                    # Entry не выделяется: его не удалить
    window.doc.delete("edit.delete", "animator", [transition_key])
    assert wires(window) == [] and len(of_type(window, "State")) == 2
    window.doc.undo.undo()
    assert len(wires(window)) == 1
    window.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    saved = json.loads((tmp_path / window.animator.key).read_text())
    assert saved["kind"] == "AnimatorGraph" and len(saved["nodes"]) == len(records(window))
    second = connect(window, first_state, second_state)                     # переходов между одной парой — сколько угодно
    assert second and len(wires(window)) == 2 and shown(window)[1] == {(first_state, second_state)}


def test_side_commands_edit_state_and_transition(window):
    panel = window.animator
    run(window, "animator_parameter", do="add", name="Trigger")
    first_state = run(window, "animator_add_state", x=0, y=0)
    second_state = run(window, "animator_add_state", x=300, y=0)
    run(window, "graph_select", section="animator", ids=[first_state])
    count = window.doc.undo.count()
    for speed in (1.5, 2.0):                                     # число печатают: одна отмена
        run(window, "animator_set", kind="state", id=first_state, values={"speed": speed, "x": 999}, merge="speed#1")
    assert values(window, first_state)["Speed"] == 2 and records(window)[first_state]["x"] == 0        # место — не поле формы
    assert window.doc.undo.count() == count + 1
    run(window, "animator_set", kind="state", id=first_state, values={"name": "  "})
    assert values(window, first_state)["Name"] == "Состояние"                     # пустое имя не берём
    assert panel.panels()["side"]["speed"] == 2 and "x" not in panel.panels()["side"]
    run(window, "animator_set", kind="state", id=first_state, values={"blend": "New Trigger", "speedParameter": "New Trigger",
                                                                       "motions": [{"clip": "a.anim", "threshold": 1, "speed": 1, "x": 0, "y": 0}]})
    assert panel.panels()["side"]["motions"] == [{"clip": "a.anim", "threshold": 1.0, "speed": 1.0, "x": 0.0, "y": 0.0}]
    transition_key = connect(window, first_state, second_state)
    condition = {"parameter": "New Trigger", "mode": "If", "value": 0}
    run(window, "animator_set", kind="transition", id=transition_key, values={"conditions": [condition], "exitTime": None})
    assert values(window, transition_key)["Conditions"] == [{"Parameter": "New Trigger", "Mode": "If", "Value": 0}] and not values(window, transition_key)["HasExitTime"]
    run(window, "graph_select", section="animator", ids=[transition_key])
    assert panel.panels()["side"]["items"][0]["conditions"][0] == {**condition, "type": "Trigger", "modes": ["If"]}
    again = connect(window, fixed(window, "AnyState"), second_state)          # из Any State: есть «можно в себя», по умолчанию — нельзя
    run(window, "graph_select", section="animator", ids=[again])
    shown_any = panel.panels()["side"]["items"][0]
    assert shown_any["any"] and shown_any["toSelf"] is False and not shown_any["exitTime"]
    run(window, "animator_set", kind="transition", id=again, values={"toSelf": True})
    assert values(window, again)["ToSelf"] is True
    run(window, "graph_select", section="animator", ids=[transition_key])
    assert not panel.panels()["side"]["items"][0]["any"]
    run(window, "animator_parameter", do="rename", name="New Trigger", value="Hit")
    assert values(window, transition_key)["Conditions"][0]["Parameter"] == "Hit"
    assert values(window, first_state)["Blend"] == values(window, first_state)["SpeedParameter"] == "Hit"
    run(window, "animator_parameter", do="default", name="Hit", value=1)
    assert panel.panels()["parameters"] == [{"name": "Hit", "type": "Trigger", "default": 1}]
    run(window, "animator_parameter", do="remove", name="Hit")
    assert not panel.panels()["parameters"] and not values(window, transition_key)["Conditions"]
    base = panel.layer
    layer = run(window, "animator_layers", do="add")
    assert {records(window)[key]["type"] for key in records(window)} == {"Entry", "AnyState", "Exit"}         # новый слой — со своими Entry, Any State, Exit
    run(window, "graph_layer", section="animator", do="open", id=layer)
    run(window, "animator_layers", do="weight", layer=layer, value=.25)
    assert panel.layer == layer and panel.panels()["layers"][1]["weight"] == .25 and panel.panels()["number"] == 1
    run(window, "animator_layers", do="remove", layer=layer)
    assert len(panel.panels()["layers"]) == 1 and panel.layer == base
    run(window, "animator_layers", do="remove", layer=base)                        # основной слой есть всегда
    assert len(panel.panels()["layers"]) == 1


def test_new_controller_goes_to_selected_object(game):           # noqa: F811
    from helpers import pony
    game.doc.select("scene", [pony(game)])
    game.animators.new_controller()
    assert game.doc.data["scene"][pony(game)]["components"]["Animator"]["Controller"] == game.animator.key != ""
    assert [game.animator.key, "Контроллер"] in game.animator.panels()["files"]


def test_double_click_on_unity_file_opens_it_once(game, tmp_path, unity):       # noqa: F811
    game.files.open_controller.emit(str(unity))
    assert game.animator.key == "Animations/T.pgcontroller" and game.tabs.currentWidget() is game.animator.host
    assert {node["name"] for node in game.animator.panels()["nodes"]} >= {"Idle", "Run", "Air"}
    made = tmp_path / "Animations/T.pgcontroller"
    made.write_text("{}")                                         # правки человека второй раз не затираются
    game.animators.bring_unity(unity)
    assert made.read_text() == "{}"


# --- группы -------------------------------------------------------------------------------------
def test_groups(window):
    panel = window.animator
    first_state, second_state, third_state = [run(window, "animator_add_state", x=step * 300, y=0) for step in range(3)]
    connect(window, first_state, second_state)
    connect(window, second_state, third_state)
    group_key = run(window, "graph_group", section="animator", ids=[second_state, third_state])
    boxes, lines = shown(window)
    assert boxes & {first_state, second_state, third_state, group_key} == {first_state, group_key} and lines == {(first_state, group_key)}                  # стрелка к b видна стрелкой к группе
    run(window, "graph_select", section="animator", ids=[group_key])
    assert panel.panels()["side"]["kind"] == "group" and panel.panels()["side"]["id"] == group_key
    view = panel.view
    run(window, "graph_enter", section="animator", group=group_key)
    boxes, lines = shown(window)
    assert panel.inside == group_key and panel.view == view + 1 and {second_state, third_state, "up"} <= boxes and lines == {("up", second_state), (second_state, third_state)}
    assert panel.panels()["path"] == [["", "Base Layer"], [group_key, "Группа"]]
    assert [first_state, "Состояние"] in run(window, "animator_outside")                   # куда вести стрелку наружу
    inner_entry, inner_exit = fixed(window, "Entry", group_key), fixed(window, "Exit", group_key)      # у группы, собранной G, — свои Entry, Any State и Exit
    inner_any, top_any = fixed(window, "AnyState", group_key), fixed(window, "AnyState")
    assert inner_any in boxes and top_any not in boxes                         # на уровне группы — её Any State
    from_any = connect(window, inner_any, third_state)
    assert records(window)[from_any]["from"][0] == top_any and (inner_any, third_state) in shown(window)[1]     # переход — у Any State слоя
    connect(window, third_state, inner_exit)
    connect(window, inner_entry, third_state)
    assert connect(window, inner_entry, inner_exit) == ""                     # так нельзя
    outward = connect(window, third_state, first_state)                        # наружу — в названное состояние
    assert outward
    assert {(third_state, inner_exit), (inner_entry, third_state), (third_state, "up")} <= shown(window)[1]
    inner = run(window, "animator_add_state", x=0, y=300)
    assert records(window)[inner]["group"] == group_key
    panel.show_live({"layers": [{"state": 1, "next": -1, "progress": .5}], "values": []})
    assert panel.live_state()["bars"] == {second_state: .5}
    run(window, "graph_enter", section="animator", group="")
    assert panel.inside == "" and panel.live_state()["bars"] == {group_key: .5}           # снаружи играет сама группа
    panel.show_live({"layers": [{"state": 0, "next": 1, "progress": .25}], "values": [1.0]})
    live = panel.live_state()
    assert live["bars"] == {first_state: .75, group_key: .25} and sorted(live["arrows"]) == sorted([[first_state, group_key], [top_any, group_key]]) and live["values"] == [1.0]
    panel.stop_live()
    assert not panel.live_state()["on"]
    run(window, "animator_dissolve", key=group_key)
    boxes, lines = shown(window)
    assert group_key not in records(window) and {first_state, second_state, third_state} <= boxes and {(first_state, second_state), (second_state, third_state)} <= lines
    assert from_any in records(window) and (top_any, third_state) in lines and inner_any not in records(window)    # переход из Any State не пропал
    window.doc.undo.undo()
    window.doc.delete("edit.delete", "animator", [group_key])
    assert of_type(window, "State") == [first_state] and wires(window) == []


def test_entry_any_state_exit_and_up_keep_their_places(window):
    """Её жалоба 20.12: Entry, Any State, Exit и «↑ наверх» не держали места. Перетаскивание пишется в файл одной
    отменой и переживает сохранение, другой уровень и повторное открытие."""
    panel = window.animator
    group_key = run(window, "graph_add", section="animator", kind="Group", x=0, y=0)
    top_entry, top_any, top_exit = (fixed(window, kind) for kind in ("Entry", "AnyState", "Exit"))
    count = window.doc.undo.count()
    run(window, "graph_move", section="animator", places={top_entry: [-700, 40], top_any: [-700, 400], top_exit: [900, 40]})
    assert window.doc.undo.count() == count + 1
    run(window, "graph_enter", section="animator", group=group_key)
    inner_any = fixed(window, "AnyState", group_key)
    run(window, "graph_move", section="animator", places={inner_any: [-500, 300], "up": [-500, 500]})
    assert window.doc.undo.count() == count + 2
    run(window, "graph_enter", section="animator", group="")
    run(window, "graph_enter", section="animator", group=group_key)              # ушли с уровня и вернулись
    places = {node["id"]: (node["x"], node["y"]) for node in panel.panels()["nodes"]}
    assert places[inner_any] == (-500, 300) and places["up"] == (-500, 500)
    run(window, "graph_enter", section="animator", group="")
    places = {node["id"]: (node["x"], node["y"]) for node in panel.panels()["nodes"]}
    assert (places[top_entry], places[top_any], places[top_exit]) == ((-700, 40), (-700, 400), (900, 40))
    key = panel.key
    window.workspace.saving.emit()
    reopened = controller_files.load(Path(window.workspace.project) / key)
    kept = {(record["type"], record.get("group", "")): (record["x"], record["y"]) for record in reopened.values() if record["type"] in ("Entry", "AnyState", "Exit")}
    assert kept[("AnyState", "")] == (-700, 400) and kept[("Exit", "")] == (900, 40) and kept[("AnyState", group_key)] == (-500, 300)
    assert next(record for record in reopened.values() if record["type"] == "Group")["up"] == [-500, 500]
    window.doc.undo.undo()                                                    # одна отмена — и «наверх», и Any State
    assert records(window)[group_key].get("up") is None and records(window)[inner_any]["y"] != 300


def test_controller_saved_with_one_any_state_gets_one_per_group(tmp_path):
    """Файл нового вида, сохранённый до 20.12 (один Any State на слой): при открытии у каждой группы появляется свой."""
    old = {"parameters": [], "layers": [{"name": "Base Layer", "weight": 1, "mask": None, "default": "", "states": {},
           "groups": {"g": {"name": "G", "x": 0, "y": 0, "parent": "", "default": "", "behaviours": []}}, "transitions": []}]}
    nodes = controller_files.parse(old)
    file = controller_files.as_file(nodes)
    for node_key in [key for key, node in file["nodes"].items() if node["type"] == "AnyState" and node.get("group")]:
        del file["nodes"][node_key]
    again = controller_files.parse(json.loads(json.dumps(file)))
    assert sorted(record.get("group", "") for record in again.values() if record["type"] == "AnyState") == ["", "g"]


def test_new_group_has_its_entry_and_exit(window):
    group_key = run(window, "graph_add", section="animator", kind="Group", x=0, y=0)
    inside = sorted(record["type"] for record in records(window).values() if record.get("group") == group_key)
    assert inside == ["AnyState", "Entry", "Exit"]


def test_state_scripts(window):
    from pg_editor.core import schema
    schema.set_project_components({"state:HitBox": {"_min": {"kind": "float", "default": .5}, "_on": {"kind": "bool", "default": False}, "Who": {"kind": "entity", "default": ""}}})
    assert "state:HitBox" not in schema.COMPONENTS and "HitBox" not in schema.COMPONENTS
    described = window.animator.panels()["scripts"]["HitBox"]
    assert [(field["name"], field["kind"], field["default"]) for field in described] == [("_min", "float", .5), ("_on", "bool", False), ("Who", "entity", "")]
    state_key = run(window, "animator_add_state", x=0, y=0)
    run(window, "graph_select", section="animator", ids=[state_key])
    scripts = [{"type": "HitBox", "values": {"_min": .2, "_on": 1}}]             # 1 вместо «да» — так приходит из Unity
    run(window, "animator_set", kind="state", id=state_key, values={"behaviours": scripts})
    assert records(window)[state_key]["behaviours"] == scripts == window.animator.panels()["side"]["behaviours"]
    run(window, "animator_set", kind="state", id=state_key, values={"behaviours": []})
    assert records(window)[state_key]["behaviours"] == []
    schema.set_project_components({})


# --- в игре -----------------------------------------------------------------------------------------
@blender
@built
def test_controller_switches_by_game_code(game, tmp_path, pole):                 # noqa: F811
    """Столб стоит, пока код не включит параметр; окно видит, что играет."""
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    one, first_state = animation_controller.add_state({**animation_controller.layer("Base")}, {**animation_controller.state("Still"), "motions": []})
    one, second_state = animation_controller.add_state(one, animation_controller.state("Bend", 300, 0, "Models/Pole.glb#Bend"))
    one, transition_key = animation_controller.connect(one, first_state, second_state)
    one = animation_controller.set_state(one, first_state, behaviours=[{"type": "Told", "values": {"word": "сюда", "Loud": 1}}, {"type": "Lost", "values": {}}])
    one = animation_controller.set_transition(one, transition_key, conditions=[{"parameter": "On", "mode": "If", "value": 0}], exitTime=None, duration=.1)
    (tmp_path / "Animations").mkdir()
    (tmp_path / "Animations/P.pgcontroller").write_text(json.dumps({"parameters": [{"name": "On", "type": "Bool", "default": 0}], "layers": [one]}))
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", item, ["components", "Animator", "Controller"], "Animations/P.pgcontroller")
    (tmp_path / "Scripts/Turn.cs").write_text("""
public struct Turner : IComponent { public float After; }
public static class TurnerSystem
{
    [System]
    public static void Run(ref Animator animator, in Turner turner, in Time time) => animator.SetBool("On", time.Total > turner.After);
}
""")
    (tmp_path / "Scripts/Told.cs").write_text("""
public sealed class Told : StateMachineBehaviour
{
    [SerializeField] private string word = "?";
    public bool Loud;
    public override void OnStateEnter(Animator animator, AnimatorStateInfo info, int layer) => Console.WriteLine($"ENTER {word} {Loud} {info.Name} {animator.Object.Name}");
    public override void OnStateExit(Animator animator, AnimatorStateInfo info, int layer) => throw new Exception("сломался");
}
""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    from pg_editor.core import schema
    assert [field.name for field in schema.BEHAVIOURS["Told"]] == ["word", "Loud"]
    win.inspector.add_component("Turner")
    win.doc.patch("x", "scene", item, ["components", "Turner", "After"], 2.5)
    win.animators.open("Animations/P.pgcontroller")
    seen = []
    win.animator.changed.connect(lambda: win.animator.live and seen.append(win.animator.live["layers"][0]["state"]))
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    pause(500)
    still = red_width(win.game_view.image)
    widths = []
    for _ in range(26):
        pause(150)
        widths.append(red_width(win.game_view.image))
    assert widths[0] < still * 1.4 and max(widths) > still * 1.8, (still, widths)
    assert {0, 1} <= set(seen), set(seen)
    heard = [text for _level, text in win.lines]
    assert any("ENTER сюда True Still" in line for line in heard) and any(line.endswith("Lost") for line in heard), heard
    assert any("Told: сломался" in line for line in heard), heard    # и игра при этом не упала


# --- само окно, мышью ---------------------------------------------------------------------------------
@pytest.fixture
def hands(game):                                                 # noqa: F811
    """Новый контроллер с двумя состояниями, открытый на вкладке «Аниматор»."""
    win = game
    win.resize(1700, 950)
    win.show()
    win.animators.new_controller()
    win.tabs.setCurrentWidget(win.animator.host)
    made = AnimatorHands(win)
    run(win, "animator_add_state", x=0, y=0)
    run(win, "animator_add_state", x=300, y=120)
    run(win, "graph_select", section="animator", ids=[])                # новое состояние выделяется (как в Unity): справа пусто
    wait(lambda: made.texts().count("Состояние") == 2 and "Entry" in made.texts(), 30000)
    wait(made.settled, 20000)                                    # картинка — под размер вкладки: мышь — по тому, что видно
    assert win.tabs.currentWidget() is win.animator.host         # окно — в своей вкладке, не отдельным окном
    return made


@built
def test_window_by_mouse(hands, monkeypatch):
    win, doc = hands.win, hands.win.doc
    menus = Menus(monkeypatch)
    first_state, second_state = of_type(win, "State")
    count = doc.undo.count()
    start = hands.middle(second_state)
    hands.drag(start, start + QPointF(-40, 40))                  # плашку — мышью (в пределах видимого поля)
    wait(lambda: records(win)[second_state]["x"] != 300, 20000)
    assert doc.undo.count() == count + 1 and win.animator.panels()["side"]["kind"] == "state" and doc.selection["animator"] == [second_state]
    wait(lambda: "Скорость" in hands.texts(), 20000)             # справа — её свойства
    pause(300)
    menus.pick = "Провести стрелку"
    hands.right_click(hands.middle(first_state))                           # стрелка: из меню, потом щелчок по второй плашке
    wait(lambda: menus.shown == ["Провести стрелку", "Сделать начальным", "Сложить в группу", "Удалить"], 20000)      # последние два — о выделенном
    pause(300)
    hands.click(hands.middle(second_state))
    wait(lambda: [(start, end) for start, end, _key in wires(win)] == [(first_state, second_state)], 20000)
    pause(300)
    hands.click(hands.between(first_state, second_state))                             # щелчок по стрелке — её переход справа
    wait(lambda: win.animator.panels()["side"]["kind"] == "transition", 20000)
    wait(lambda: "Добавить условие" in hands.texts(), 20000)
    hands.move(hands.between(first_state, second_state), Qt.MouseButton.NoButton)
    hands.view.setFocus()
    QTest.keyClick(hands.view, Qt.Key.Key_Delete)                # Delete — окну, а не сцене
    wait(lambda: not wires(win), 20000)
    assert len(of_type(win, "State")) == 2 and len(doc.data["scene"]) > 0
    pause(300)
    menus.pick = "Новая группа"
    hands.right_click(hands.middle(first_state) + QPointF(0, 150))         # пустое место: новое состояние и группа
    wait(lambda: menus.shown == ["Новое состояние", "Новая группа"], 20000)
    wait(lambda: len(of_type(win, "Group")) == 1, 20000)
    group_key = of_type(win, "Group")[0]
    wait(lambda: "Группа" in hands.texts(), 20000)
    pause(300)
    hands.click(hands.middle(group_key))
    hands.click(hands.middle(group_key))                                 # двойной щелчок открывает группу
    wait(lambda: win.animator.inside == group_key, 20000)
    wait(lambda: "› Группа" in hands.texts(), 20000)             # путь сверху
    hands.choose("Base Layer")                                   # щелчок по пути — обратно
    wait(lambda: win.animator.inside == "", 20000)
    hands.choose("Параметры")                                    # левая колонка: вкладка и «＋» с меню типов
    menus.pick = "Float"
    hands.choose("＋")
    wait(lambda: menus.shown == ["Float", "Int", "Bool", "Trigger"], 20000)
    wait(lambda: [parameter["name"] for parameter in win.animator.panels()["parameters"]] == ["New Float"], 20000)
    hands.choose("Слои")                                         # слои: щелчок по строке, «Кости…» — окошко маски
    added = run(win, "animator_layers", do="add")
    hands.choose("Layer 2")
    wait(lambda: win.animator.layer == added, 20000)
    pause(600)
    hands.choose("Кости…")
    wait(lambda: "OK" in hands.texts(), 20000)
    hands.choose("✓")                                            # сняли «все кости»: у слоя теперь маска (костей нет — пустая)
    pause(300)
    hands.choose("OK")
    wait(lambda: win.animator.mask(added) == [], 20000)
    assert not errors(win), errors(win)


@built
def test_her_controller_shot(game):                              # noqa: F811
    """Снимок окна на её контроллере — вид до и после переделок (её правило: вид не хуже). Файл только читается:
    PG_PONY — путь к нему, PG_SHOT — куда положить снимок. Без них тест ничего не делает."""
    import os
    source, shot = os.environ.get("PG_PONY"), os.environ.get("PG_SHOT")
    if not source or not shot:
        return
    win = game
    win.resize(1700, 950)
    win.show()
    key = "Animations/Pony.pgcontroller"
    target = win.workspace.project and __import__("pathlib").Path(win.workspace.project) / key
    target.parent.mkdir(exist_ok=True)
    shutil.copyfile(source, target)                              # в проект теста (временная папка), не в её проект
    win.animators.open_key(key)
    win.tabs.setCurrentWidget(win.animator.host)
    made = AnimatorHands(win)
    wait(lambda: "Entry" in made.texts(), 30000)
    wait(made.settled, 20000)
    pause(1500)
    win.animator.host.grab().save(shot)
