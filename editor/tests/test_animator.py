"""Окно «Аниматор» и контроллеры анимаций."""
import json
import shutil

import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from pg_editor.core import controller as ctl, unity_controller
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
    assert [(p["name"], p["type"], p["default"]) for p in controller["parameters"]] == [("Fly Direction", "Float", .25), ("Ground", "Bool", 1), ("Hit", "Trigger", 0)]
    base = controller["layers"][0]
    names = {s["name"]: s for s in base["states"].values()}
    assert set(names) == {"Idle", "Run", "Air/Fly"} and base["states"][base["default"]]["name"] == "Idle"
    assert names["Run"]["blend"] == "Fly Direction" and [(m["clip"], m["threshold"], m["speed"]) for m in names["Run"]["motions"]] == [
        ("Animations/Stand.anim", 0, 1), ("Animations/Run Fast.anim", 1, 2.5)]
    assert names["Run"]["y"] == -40.5 and names["Run"]["speed"] == 2
    links = {(base["states"][t["from"]]["name"], base["states"][t["to"]]["name"]): t for t in base["transitions"]}
    assert set(links) == {("Idle", "Run"), ("Run", "Air/Fly"), ("Air/Fly", "Idle")}          # выход из вложенного — к началу
    assert links["Idle", "Run"]["conditions"] == [{"parameter": "Fly Direction", "mode": "Greater", "value": .5}, {"parameter": "Ground", "mode": "IfNot", "value": 0}]
    assert links["Idle", "Run"]["exitTime"] is None and links["Run", "Air/Fly"]["exitTime"] == .8 and not links["Run", "Air/Fly"]["fixed"]
    assert lost == {"1 clips"}                                   # zzz в проекте нет


@pytest.mark.parametrize("text", ["", "мусор", "--- !u!91 &1\nAnimatorController:\n"])
def test_not_a_controller(tmp_path, text):
    (tmp_path / "a.controller").write_text(text)
    try:
        controller, _lost = unity_controller.convert(tmp_path / "a.controller", tmp_path)
        assert controller["layers"]
    except ValueError:
        assert "91" not in text


@pytest.mark.parametrize("raw", ["[]", "{", '{"parameters": 5}', '{"parameters": [], "layers": [5]}'])
def test_broken_controller_is_refused(tmp_path, raw):
    (tmp_path / "a.pgcontroller").write_text(raw)
    with pytest.raises(ValueError):
        ctl.load(tmp_path / "a.pgcontroller")


def test_renaming_and_removing_parameter_reaches_everything():
    c = ctl.add_parameter(ctl.empty(), "Float")
    one, a = ctl.add_state(c["layers"][0], {**ctl.state("A"), "blend": "New Float", "speedParameter": "New Float"})
    one, b = ctl.add_state(one, ctl.state("B"))
    one, t = ctl.connect(one, a, b)
    c = ctl.with_layer(c, 0, ctl.set_transition(one, t, conditions=[ctl.new_condition(c)]))
    c = ctl.rename_parameter(c, "New Float", "Move")
    one = c["layers"][0]
    assert one["states"][a]["blend"] == one["states"][a]["speedParameter"] == ctl.find_transition(one, t)["conditions"][0]["parameter"] == "Move"
    assert ctl.find_transition(ctl.remove_parameter(c, "Move")["layers"][0], t)["conditions"] == []
    assert ctl.remove_state(one, b)["transitions"] == [] and ctl.remove_state(one, a)["default"] == b


# --- окно ---------------------------------------------------------------------------------------
@pytest.fixture
def window(game, tmp_path):                                      # noqa: F811
    game.animators.new()
    game.tabs.setCurrentWidget(game.animator)
    return game


def layer(win):
    return win.animator.controller["layers"][win.animator.layer]


def test_states_arrows_and_undo_by_mouse(window, tmp_path):
    graph = window.animator.graph
    graph.add_state(QPointF(0, 0))
    graph.add_state(QPointF(300, 0), "Animations/Run.anim")
    a, b = layer(window)["states"]
    assert layer(window)["default"] == a and layer(window)["states"][b]["name"] == "Run"
    graph.fit()
    graph.start_wire(graph.states[a])
    QTest.mouseClick(graph.viewport(), Qt.MouseButton.LeftButton, pos=graph.mapFromScene(graph.states[b].middle()))
    assert [(t["from"], t["to"]) for t in layer(window)["transitions"]] == [(a, b)]
    graph.arrows[a, b].setSelected(True)
    assert window.animator.kind == "transition" and window.animator.side.ids
    graph.setFocus()
    QTest.keyClick(graph, Qt.Key.Key_Delete)
    assert layer(window)["transitions"] == [] and len(layer(window)["states"]) == 2
    window.doc.undo.undo()
    assert len(layer(window)["transitions"]) == 1
    window.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert ctl.load(tmp_path / window.animator.key) == window.animator.controller


def test_side_panel_edits_state_and_transition(window):
    panel = window.animator
    panel.lists.edited.emit(ctl.add_parameter(panel.controller, "Trigger"))
    panel.graph.add_state(QPointF(0, 0))
    panel.graph.add_state(QPointF(300, 0))
    a, b = layer(window)["states"]
    panel.graph.states[a].setSelected(True)
    panel.side._set_state(a, speed=2.0)
    assert layer(window)["states"][a]["speed"] == 2
    one, t = ctl.connect(layer(window), a, b)
    panel._write_layer(one)
    panel.graph.scene().clearSelection()
    panel.graph.arrows[a, b].setSelected(True)
    panel.side._set(t, conditions=[ctl.new_condition(panel.controller)], exitTime=None)
    assert ctl.find_transition(layer(window), t)["conditions"] == [{"parameter": "New Trigger", "mode": "If", "value": 0}]
    panel.lists._add_layer()
    panel._choose_layer(1)
    panel.lists._remove_layer()
    assert len(panel.controller["layers"]) == 1 and panel.layer == 0


def test_new_controller_goes_to_selected_object(game):           # noqa: F811
    from helpers import pony
    game.doc.select("scene", [pony(game)])
    game.animators.new()
    assert game.doc.data["scene"][pony(game)]["components"]["Animator"]["Controller"] == game.animator.key != ""


def test_double_click_on_unity_file_opens_it_once(game, tmp_path, unity):       # noqa: F811
    game.files.open_controller.emit(str(unity))
    assert game.animator.key == "Animations/T.pgcontroller" and game.tabs.currentWidget() is game.animator
    made = tmp_path / "Animations/T.pgcontroller"
    made.write_text(json.dumps(ctl.empty()))                     # правки человека второй раз не затираются
    game.animators.bring_unity(unity)
    assert json.loads(made.read_text()) == ctl.empty()


# --- в игре -----------------------------------------------------------------------------------------
@blender
@built
def test_controller_switches_by_game_code(game, tmp_path, pole):                 # noqa: F811
    """Столб стоит, пока код не включит параметр; окно видит, что играет."""
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    one, a = ctl.add_state({**ctl.layer("Base")}, {**ctl.state("Still"), "motions": []})
    one, b = ctl.add_state(one, ctl.state("Bend", 300, 0, "Models/Pole.glb#Bend"))
    one, t = ctl.connect(one, a, b)
    one = ctl.set_transition(one, t, conditions=[{"parameter": "On", "mode": "If", "value": 0}], exitTime=None, duration=.1)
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
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    win.inspector.add_component("Turner")
    win.doc.patch("x", "scene", item, ["components", "Turner", "After"], 2.5)
    win.animators.open("Animations/P.pgcontroller")
    seen = []
    win.animator.graph.show_live = lambda order, state, next_state, progress: seen.append(state)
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
    assert not errors(win), errors(win)
