"""Пульт для агентов."""
import json
import os
from pathlib import Path
import stat

import pytest
from PyQt6.QtCore import QProcess, QProcessEnvironment

from helpers import pony
from pg_editor.app.remote import Remote
from test_engine import wait

PGCTL = str(Path(__file__).parents[2] / "pgctl")


@pytest.fixture
def agent(win, tmp_path):
    remote = Remote(win, str(tmp_path / "s.sock"))
    assert remote.start()
    win.agent_path = remote.path

    def ask(do, **arguments):
        return remote._answer(json.dumps({"do": do, "with": arguments}).encode())
    yield ask
    remote.stop()


def good(answer):
    assert answer["ok"], answer
    return answer["result"]


def test_look_and_edit_with_undo(win, agent):
    assert any(entity["name"] == "Pony" for entity in good(agent("scene")))
    box_id = good(agent("create", preset="cube", name="Box", position=[1, 2, 3]))
    assert good(agent("get", id=box_id))["components"]["Transform"]["Position"] == [1, 2, 3]
    good(agent("add_component", id=box_id, component="RigidBody"))
    good(agent("set", id=box_id, component="RigidBody", field="Mass", value=5))
    assert win.doc.data["scene"][box_id]["components"]["RigidBody"]["Mass"] == 5
    good(agent("delete", id=box_id))
    for _ in range(4):
        win.doc.undo.undo()                                      # человек отменил всё, что сделал агент
    assert box_id not in win.doc.data["scene"]


@pytest.mark.parametrize("do,arguments", [
    ("nope", {}), ("get", {}), ("get", {"id": "zzz"}), ("create", {"preset": "nope"}), ("get", {"id": "x", "extra": 1}),
    ("screenshot", {"what": "/etc/passwd"}), ("save", {}), ("create", {"preset": "cube", "position": "here"}), ("create", {"preset": "cube", "parent": "zzz"})])
def test_mistakes_are_explained_and_change_nothing(win, agent, do, arguments):
    before = dict(win.doc.data["scene"])
    answer = agent(do, **arguments)
    assert not answer["ok"] and answer["error"]
    assert win.doc.data["scene"] == before


@pytest.mark.parametrize("field,value", [("Position", [1, 2]), ("Position", "x"), ("Nope", 1)])
def test_wrong_values_are_refused(win, agent, field, value):
    assert not agent("set", id=pony(win), component="Transform", field=field, value=value)["ok"]
    assert not agent("set", id=pony(win), component="MeshRenderer", field="Mesh", value="Nope")["ok"]


@pytest.mark.parametrize("line", [b"", b"[]", b"junk", b'{"do": 5}', b'{"with": {}}', b'{"do":"scene","with":[1]}'])
def test_junk_does_not_crash(win, agent, line):
    remote = win.findChild(Remote)
    assert remote._answer(line)["ok"] is False


def test_screenshot_and_console(win, agent):
    path = good(agent("screenshot", what="scene"))
    assert Path(path).stat().st_size > 1000
    Path(path).unlink()
    good(agent("rename", id=pony(win), name="Twilight"))
    assert any("🤖" in message["text"] and "Twilight" in message["text"] for message in good(agent("console")))      # человек это видит


def run(path, *arguments, stdin=None):
    process = QProcess()
    env = QProcessEnvironment.systemEnvironment()
    env.insert("PG_SOCKET", path)
    process.setProcessEnvironment(env)
    process.start(PGCTL, list(arguments))
    if stdin:
        process.write(stdin)
        process.closeWriteChannel()
    wait(lambda: process.state() == QProcess.ProcessState.NotRunning)
    return process.exitCode(), bytes(process.readAllStandardOutput()).decode()


def test_command_line_and_privacy(win, agent):
    assert stat.S_IMODE(os.stat(win.agent_path).st_mode) & 0o077 == 0        # чужим пользователям нельзя
    code, out = run(win.agent_path, "create", "preset=sphere", "position=[0, 5, 0]")
    assert code == 0 and json.loads(out) in win.doc.data["scene"]
    code, out = run(win.agent_path, "get", "id=zzz")
    assert code == 1 and "no entity" in out
    assert run(win.agent_path + "x", "scene")[0] == 1                        # редактор не запущен


def test_mcp(win, agent):
    lines = [{"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {}}, {"jsonrpc": "2.0", "method": "notifications/initialized"},
             {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
             {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "create", "arguments": {"preset": "cube"}}},
             {"jsonrpc": "2.0", "id": 4, "method": "nope"}]
    code, out = run(win.agent_path, "mcp", stdin="".join(json.dumps(line) + "\n" for line in lines).encode())
    replies = {reply["id"]: reply for reply in map(json.loads, out.splitlines())}
    assert replies[1]["result"]["serverInfo"]["name"] == "pg-engine"
    tools = {tool["name"]: tool for tool in replies[2]["result"]["tools"]}
    assert tools["set"]["inputSchema"]["required"] == ["id", "component", "field", "value"]
    assert json.loads(replies[3]["result"]["content"][0]["text"]) in win.doc.data["scene"]
    assert "error" in replies[4]


def test_second_editor_does_not_steal(win, agent):
    assert not Remote(win, win.agent_path).start()


def test_press_holds_keys_in_the_running_game(win, agent):
    assert not agent("press", keys="Key/W")["ok"]                  # игра не идёт — понятный отказ
    view, sent = win.game_view, []
    view.playing, view.session, view._send = True, object(), lambda **options: sent.append(set(view.pressed))
    assert good(agent("press", keys=["Key/W", "Key/Space"], seconds=0.2)) == ["Key/W", "Key/Space"]
    assert sent[-1] == {"Key/W", "Key/Space"}
    wait(lambda: sent[-1] == set(), 2000)                        # отпущены сами
    view.playing, view.session = False, None


def test_choices_for_a_field_that_is_not_a_component_field(win, agent):
    """Клип на дорожке Timeline — не поле компонента: окно называет вид поля (kind), и редактор отдаёт список клипов.
    Без этого форма клипа показывала путь файла вместо названия и ничего не давала выбрать."""
    assert good(agent("choices", id="", component="Timeline", field="clip", kind="clip"))[0] == ["", ""]
    refused = agent("choices", id="", component="Timeline", field="clip")
    assert not refused["ok"] and "no field" in refused["error"]             # вид не назвали — по-прежнему отказ
