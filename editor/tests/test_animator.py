"""Контроллеры анимаций и окно «Аниматор» (оно на C#: engine/src/PG.Editor/Animators). Правила контроллера и команды окна —
без движка; само окно мышью в своей вкладке — тесты с @built в конце. Части окна по отдельности — AnimatorTests.cs."""
import json
import shutil

import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtTest import QTest

from pg_editor.core.anim import controller as ctl, controller_groups as groups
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
    assert [(p["name"], p["type"], p["default"]) for p in controller["parameters"]] == [("Fly Direction", "Float", .25), ("Ground", "Bool", 1), ("Hit", "Trigger", 0)]
    base = controller["layers"][0]
    names = {s["name"]: s for s in base["states"].values()}
    assert set(names) == {"Idle", "Run", "Fly"} and base["groups"]["22"]["name"] == "Air" and names["Fly"]["group"] == "22" and base["groups"]["22"]["x"] == 500 and base["states"][base["default"]]["name"] == "Idle"
    assert names["Run"]["blend"] == "Fly Direction" and [(m["clip"], m["threshold"], m["speed"]) for m in names["Run"]["motions"]] == [
        ("Animations/Stand.anim", 0, 1), ("Animations/Run Fast.anim", 1, 2.5)]
    assert names["Run"]["y"] == -40.5 and names["Run"]["speed"] == 2
    links = {tuple((base["states"].get(t[e]) or base["groups"].get(t[e]) or {"name": t[e]})["name"] for e in ("from", "to")): t for t in base["transitions"]}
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
    run = next(s for s in controller["layers"][0]["states"].values() if s["name"] == "Run")
    assert (run["tree"], run["blend"], run["blendY"]) == ("Cartesian", "Fly Direction", "Hit") and [(m["x"], m["y"]) for m in run["motions"]] == [(0, 0), (-.5, 2)]
    assert lost == {"1 clips"}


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
    game.tabs.setCurrentWidget(game.animator.host)
    return game


def layer(win):
    return win.animator.controller["layers"][win.animator.layer]


def test_unity_mask_becomes_bones(unity, tmp_path):
    (tmp_path / "Masks").mkdir()
    (tmp_path / "Masks/Head.mask.meta").write_text("guid: mmm\n")
    (tmp_path / "Masks/Head.mask").write_text("AvatarMask:\n  m_Elements:\n  - m_Path: \n    m_Weight: 1\n  - m_Path: Armature/Hip\n    m_Weight: 0\n  - m_Path: Armature/Hip/Neck 1\n    m_Weight: 1\n")
    unity.write_text(UNITY.replace("m_Mask: {fileID: 0}", "m_Mask: {fileID: 31900000, guid: mmm, type: 2}"))
    controller, lost = unity_controller.convert(unity, tmp_path)
    assert controller["layers"][0]["mask"] == ["Neck 1"] and lost == {"1 clips"}
    (tmp_path / "Masks/Head.mask").unlink()
    controller, lost = unity_controller.convert(unity, tmp_path)
    assert controller["layers"][0]["mask"] is None and "AvatarMask (Base Layer)" in lost


def test_mask_is_set_by_the_window_command(window):
    run(window, "animator_layers", do="add")
    run(window, "animator_layers", do="mask", number=1, value=["Neck", "Head"])
    assert window.animator.controller["layers"][1]["mask"] == ["Head", "Neck"]
    assert run(window, "animator_bones", layer=1) == {"bones": [], "mask": ["Head", "Neck"]}        # модели с контроллером в сцене нет
    assert window.animator.state()["layers"][1] == {"name": "Layer 1", "weight": 1.0, "masked": True}
    run(window, "animator_layers", do="mask", number=1, value=None)
    assert window.animator.controller["layers"][1]["mask"] is None
    window.animator.set_mask(1, ["Leg"])
    assert window.animator.controller["layers"][1]["mask"] == ["Leg"]


def shown(window):
    """Плашки и стрелки, которые показывает окно: ({id}, {(начало, конец)})."""
    state = window.animator.state()
    return {n["id"] for n in state["nodes"]}, {(a["from"], a["to"]) for a in state["arrows"]}


def test_states_arrows_and_undo(window, tmp_path):
    a = run(window, "animator_add_state", x=0, y=0)
    b = run(window, "animator_add_state", x=300, y=0, clip="Animations/Run.anim")
    assert list(layer(window)["states"]) == [a, b]
    assert layer(window)["default"] == a and layer(window)["states"][b]["name"] == "Run"
    t = run(window, "animator_connect", start=a, end=b)
    assert [(x["from"], x["to"], x["id"]) for x in layer(window)["transitions"]] == [(a, b, t)]
    assert run(window, "animator_connect", start=a, end=a) == ""                 # в себя — нельзя
    assert shown(window) == ({a, b, "entry:", "any", "exit"}, {(a, b)})
    first = {n["id"]: n["first"] for n in window.animator.state()["nodes"]}
    assert first[a] and not first[b]
    run(window, "animator_pick", kind="transition", ids=[t])
    side = window.animator.state()["side"]
    assert side["kind"] == "transition" and side["items"][0]["title"] == "Состояние  →  Run" and side["items"][0]["timing"]
    run(window, "animator_move", places={b: [320, 40]})
    assert (layer(window)["states"][b]["x"], layer(window)["states"][b]["y"]) == (320, 40)
    run(window, "animator_remove", transitions=[t])
    assert layer(window)["transitions"] == [] and len(layer(window)["states"]) == 2
    assert window.animator.state()["side"] == {"kind": ""}                       # выбранного перехода больше нет
    window.doc.undo.undo()
    assert len(layer(window)["transitions"]) == 1
    window.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert ctl.load(tmp_path / window.animator.key) == window.animator.controller


def test_side_commands_edit_state_and_transition(window):
    panel = window.animator
    run(window, "animator_parameter", do="add", name="Trigger")
    a = run(window, "animator_add_state", x=0, y=0)
    b = run(window, "animator_add_state", x=300, y=0)
    run(window, "animator_pick", kind="state", ids=[a])
    count = window.doc.undo.count()
    for speed in (1.5, 2.0):                                     # число печатают: одна отмена
        run(window, "animator_set", kind="state", id=a, values={"speed": speed, "x": 999}, merge="speed#1")
    assert layer(window)["states"][a]["speed"] == 2 and layer(window)["states"][a]["x"] == 0        # место — не поле формы
    assert window.doc.undo.count() == count + 1
    run(window, "animator_set", kind="state", id=a, values={"name": "  "})
    assert layer(window)["states"][a]["name"] == "Состояние"                     # пустое имя не берём
    assert panel.state()["side"]["speed"] == 2 and "x" not in panel.state()["side"]
    t = run(window, "animator_connect", start=a, end=b)
    run(window, "animator_set", kind="transition", id=t, values={"conditions": [ctl.new_condition(panel.controller)], "exitTime": None})
    assert ctl.find_transition(layer(window), t)["conditions"] == [{"parameter": "New Trigger", "mode": "If", "value": 0}]
    run(window, "animator_pick", kind="transition", ids=[t])
    assert panel.state()["side"]["items"][0]["conditions"][0] == {"parameter": "New Trigger", "mode": "If", "value": 0, "type": "Trigger", "modes": ["If"]}
    again = run(window, "animator_connect", start="any", end=b)                  # из Any State: есть «можно в себя», по умолчанию — нельзя
    run(window, "animator_pick", kind="transition", ids=[again])
    shown_any = panel.state()["side"]["items"][0]
    assert shown_any["any"] and shown_any["toSelf"] is False and not panel.state()["side"]["items"][0]["exitTime"]
    run(window, "animator_set", kind="transition", id=again, values={"toSelf": True})
    assert ctl.find_transition(layer(window), again)["toSelf"] is True
    run(window, "animator_pick", kind="transition", ids=[t])
    assert not panel.state()["side"]["items"][0]["any"]
    run(window, "animator_parameter", do="rename", name="New Trigger", value="Hit")
    assert ctl.find_transition(layer(window), t)["conditions"][0]["parameter"] == "Hit"
    run(window, "animator_parameter", do="default", name="Hit", value=1)
    assert panel.controller["parameters"] == [{"name": "Hit", "type": "Trigger", "default": 1}]
    run(window, "animator_parameter", do="remove", name="Hit")
    assert not panel.controller["parameters"] and not ctl.find_transition(layer(window), t)["conditions"]
    run(window, "animator_layers", do="add")
    run(window, "animator_layer", number=1)
    run(window, "animator_layers", do="weight", number=1, value=.25)
    assert panel.layer == 1 and panel.controller["layers"][1]["weight"] == .25
    run(window, "animator_layers", do="remove", number=1)
    assert len(panel.controller["layers"]) == 1 and panel.layer == 0
    run(window, "animator_layers", do="remove", number=0)                        # основной слой есть всегда
    assert len(panel.controller["layers"]) == 1


def test_new_controller_goes_to_selected_object(game):           # noqa: F811
    from helpers import pony
    game.doc.select("scene", [pony(game)])
    game.animators.new()
    assert game.doc.data["scene"][pony(game)]["components"]["Animator"]["Controller"] == game.animator.key != ""
    assert [game.animator.key, "Контроллер"] in game.animator.state()["files"]


def test_double_click_on_unity_file_opens_it_once(game, tmp_path, unity):       # noqa: F811
    game.files.open_controller.emit(str(unity))
    assert game.animator.key == "Animations/T.pgcontroller" and game.tabs.currentWidget() is game.animator.host
    made = tmp_path / "Animations/T.pgcontroller"
    made.write_text(json.dumps(ctl.empty()))                     # правки человека второй раз не затираются
    game.animators.bring_unity(unity)
    assert json.loads(made.read_text()) == ctl.empty()


# --- группы -------------------------------------------------------------------------------------
def test_groups(window):
    panel = window.animator
    a, b, c = [run(window, "animator_add_state", x=n * 300, y=0) for n in range(3)]
    run(window, "animator_connect", start=a, end=b)
    run(window, "animator_connect", start=b, end=c)
    g = run(window, "animator_gather", keys=[b, c])
    boxes, lines = shown(window)
    assert boxes & {a, b, c, g} == {a, g} and lines == {(a, g)}                  # стрелка к b видна стрелкой к группе
    run(window, "animator_pick", kind="group", ids=[g])
    assert panel.state()["side"]["kind"] == "group" and panel.state()["side"]["id"] == g
    view = panel.view
    run(window, "animator_enter", group=g)
    boxes, lines = shown(window)
    assert panel.group == g and panel.view == view + 1 and {b, c, "up", "exit"} <= boxes and lines == {("up", b), (b, c)}
    assert panel.state()["path"] == [["", "Base Layer"], [g, "Группа"]]
    assert [a, "Состояние"] in run(window, "animator_outside")                   # куда вести стрелку наружу
    run(window, "animator_connect", start=c, end="exit")
    run(window, "animator_connect", start="entry:", end=c)
    assert run(window, "animator_connect", start="entry:", end="exit") == ""     # так нельзя
    assert run(window, "animator_connect", start="any", end="exit") == ""
    assert run(window, "animator_connect", start=c, end="up") == ""              # наружу — только в названное состояние
    assert {(c, "exit"), ("entry:", c)} <= shown(window)[1] and len(layer(window)["transitions"]) == 4
    inner = run(window, "animator_add_state", x=0, y=300)
    assert layer(window)["states"][inner]["group"] == g
    panel.show_live({"layers": [{"state": 1, "next": -1, "progress": .5}], "values": []})
    assert panel.live_state()["bars"] == {b: .5}
    run(window, "animator_enter", group="")
    assert panel.group == "" and panel.live_state()["bars"] == {g: .5}           # снаружи играет сама группа
    panel.show_live({"layers": [{"state": 0, "next": 1, "progress": .25}], "values": [1.0]})
    live = panel.live_state()
    assert live["bars"] == {a: .75, g: .25} and live["arrows"] == [[a, g]] and live["values"] == [1.0]
    panel.stop_live()
    assert not panel.live_state()["on"]
    window.doc.undo.undo()
    run(window, "animator_dissolve", key=g)
    boxes, lines = shown(window)
    assert not layer(window)["groups"] and {a, b, c} <= boxes and {(a, b), (b, c)} <= lines
    window.doc.undo.undo()
    run(window, "animator_remove", keys=[g])
    assert list(layer(window)["states"]) == [a] and not layer(window)["transitions"]


@pytest.mark.parametrize("raw", [{"a": {"parent": "b"}, "b": {"parent": "a"}}, {"a": {"parent": "a"}}, {"a": {"parent": "нет", "default": "нет"}}])
def test_looped_groups_do_not_hang(tmp_path, raw):
    text = {"parameters": [], "layers": [{"name": "L", "groups": raw, "states": {"s": {"name": "S", "group": "a"}}, "transitions": [{"from": "s", "to": "exit"}, {"from": "entry:?", "to": "s"}]}]}
    (tmp_path / "a.pgcontroller").write_text(json.dumps(text))
    one = ctl.load(tmp_path / "a.pgcontroller")["layers"][0]
    assert len(one["transitions"]) == 1 and groups.chain(one, "s") and groups.ends(one, one["transitions"][0], "a")
    groups.remove(one, "a"), groups.dissolve(one, "a")


def test_state_scripts(window):
    from pg_editor.core import schema
    schema.set_project_components({"state:HitBox": {"_min": {"kind": "float", "default": .5}, "_on": {"kind": "bool", "default": False}, "Who": {"kind": "entity", "default": ""}}})
    assert "state:HitBox" not in schema.COMPONENTS and "HitBox" not in schema.COMPONENTS
    described = window.animator.state()["scripts"]["HitBox"]
    assert [(f["name"], f["kind"], f["default"]) for f in described] == [("_min", "float", .5), ("_on", "bool", False), ("Who", "entity", "")]
    a = run(window, "animator_add_state", x=0, y=0)
    run(window, "animator_pick", kind="state", ids=[a])
    scripts = [{"type": "HitBox", "values": {"_min": .2, "_on": 1}}]             # 1 вместо «да» — так приходит из Unity
    run(window, "animator_set", kind="state", id=a, values={"behaviours": scripts})
    assert layer(window)["states"][a]["behaviours"] == scripts == window.animator.state()["side"]["behaviours"]
    run(window, "animator_set", kind="state", id=a, values={"behaviours": []})
    assert layer(window)["states"][a]["behaviours"] == []
    schema.set_project_components({})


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
    one = ctl.set_state(one, a, behaviours=[{"type": "Told", "values": {"word": "сюда", "Loud": 1}}, {"type": "Lost", "values": {}}])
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
    assert [f.name for f in schema.BEHAVIOURS["Told"]] == ["word", "Loud"]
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
    win.animators.new()
    win.tabs.setCurrentWidget(win.animator.host)
    made = AnimatorHands(win)
    run(win, "animator_add_state", x=0, y=0)
    run(win, "animator_add_state", x=300, y=120)
    wait(lambda: made.texts().count("Состояние") == 2 and "Entry" in made.texts(), 30000)
    pause(500)
    assert win.tabs.currentWidget() is win.animator.host         # окно — в своей вкладке, не отдельным окном
    return made


@built
def test_window_by_mouse(hands, monkeypatch):
    win, doc = hands.win, hands.win.doc
    menus = Menus(monkeypatch)
    a, b = layer(win)["states"]
    count = doc.undo.count()
    start = hands.middle(b)
    hands.drag(start, start + QPointF(-40, 40))                  # плашку — мышью (в пределах видимого поля)
    wait(lambda: layer(win)["states"][b]["x"] != 300, 20000)
    assert doc.undo.count() == count + 1 and win.animator.kind == "state" and win.animator.ids == [b]
    wait(lambda: "Скорость" in hands.texts(), 20000)             # справа — её свойства
    pause(300)
    menus.pick = "Провести стрелку"
    hands.right_click(hands.middle(a))                           # стрелка: из меню, потом щелчок по второй плашке
    wait(lambda: menus.shown == ["Провести стрелку", "Сделать начальным", "Сложить в группу", "Удалить"], 20000)      # последние два — о выделенном
    pause(300)
    hands.click(hands.middle(b))
    wait(lambda: [(t["from"], t["to"]) for t in layer(win)["transitions"]] == [(a, b)], 20000)
    pause(300)
    hands.click(hands.between(a, b))                             # щелчок по стрелке — её переход справа
    wait(lambda: win.animator.kind == "transition", 20000)
    wait(lambda: "Добавить условие" in hands.texts(), 20000)
    hands.move(hands.between(a, b), Qt.MouseButton.NoButton)
    hands.view.setFocus()
    QTest.keyClick(hands.view, Qt.Key.Key_Delete)                # Delete — окну, а не сцене
    wait(lambda: not layer(win)["transitions"], 20000)
    assert len(layer(win)["states"]) == 2 and len(doc.data["scene"]) > 0
    pause(300)
    menus.pick = "Новая группа"
    hands.right_click(hands.middle(a) + QPointF(0, 150))         # пустое место: новое состояние и группа
    wait(lambda: menus.shown == ["Новое состояние", "Новая группа"], 20000)
    wait(lambda: len(layer(win)["groups"]) == 1, 20000)
    g = next(iter(layer(win)["groups"]))
    wait(lambda: "Группа" in hands.texts(), 20000)
    pause(300)
    hands.click(hands.middle(g))
    hands.click(hands.middle(g))                                 # двойной щелчок открывает группу
    wait(lambda: win.animator.group == g, 20000)
    wait(lambda: "› Группа" in hands.texts(), 20000)             # путь сверху
    hands.choose("Base Layer")                                   # щелчок по пути — обратно
    wait(lambda: win.animator.group == "", 20000)
    hands.choose("Параметры")                                    # левая колонка: вкладка и «＋» с меню типов
    menus.pick = "Float"
    hands.choose("＋")
    wait(lambda: menus.shown == ["Float", "Int", "Bool", "Trigger"], 20000)
    wait(lambda: [p["name"] for p in win.animator.controller["parameters"]] == ["New Float"], 20000)
    hands.choose("Слои")                                         # слои: щелчок по строке, «Кости…» — окошко маски
    run(win, "animator_layers", do="add")
    hands.choose("Layer 1")
    wait(lambda: win.animator.layer == 1, 20000)
    pause(600)
    hands.choose("Кости…")
    wait(lambda: "OK" in hands.texts(), 20000)
    hands.choose("✓")                                            # сняли «все кости»: у слоя теперь маска (костей нет — пустая)
    pause(300)
    hands.choose("OK")
    wait(lambda: win.animator.controller["layers"][1]["mask"] == [], 20000)
    assert not errors(win), errors(win)
