"""Файлы данных .pgdata — наш ScriptableObject."""
import json

import pytest

from helpers import pony, groups
from pg_editor.core.assets import data_files
from pg_editor.core import schema
from test_engine import built, wait
from test_play import build, errors, game, pause, play          # noqa: F401

CLASS = """
public enum Mood { Calm, Angry }

public sealed class EnemyData : GameData
{
    [Header("Бой")]
    [Range(0, 100)] public float Health = 30;
    public Mood Mood = Mood.Angry;
    [SerializeField] private int secret = 5;
    public DataLink<EnemyData> Stronger;

    public int Secret => secret;
}

public partial struct Enemy : IComponent
{
    public DataLink<EnemyData> Stats;
    [HideInInspector] public float Told;

    void Update()
    {
        if (Stats.Value.Health == Told) return;
        Told = Stats.Value.Health;
        Console.WriteLine($"HP {Told} {Stats.Value.Mood} {Stats.Value.Secret} {Stats.Exists} {Stats.Value.Stronger.Value.Health}");
    }
}
"""


@built
def test_whole_path_and_live_edit(game, tmp_path):               # noqa: F811
    win = game
    (tmp_path / "Scripts/Enemy.cs").write_text(CLASS)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    assert [field.name for field in schema.DATA["EnemyData"] if field.kind != "header"] == ["Health", "Mood", "secret", "Stronger"] and "EnemyData" not in schema.COMPONENTS
    (tmp_path / "Data").mkdir()
    win.files.data_requested.emit(str(tmp_path / "Data"), "EnemyData")
    win.files.data_requested.emit(str(tmp_path / "Data"), "EnemyData")
    first, second = "Data/EnemyData.pgdata", "Data/EnemyData 2.pgdata"
    win.assets.open_settings(tmp_path / second)
    assert win.inspector.section == "data" and win.inspector.ids == [second] and groups(win)
    win.doc.patch("x", "data", second, ["values", "Health"], 99.0)
    win.assets.open_settings(tmp_path / first)
    win.inspector.edits.patch([first], ("values", "Stronger"), second)
    win.inspector.edits.patch([first], ("values", "Mood"), "Calm")
    win.doc.select("scene", [pony(win)])
    win.inspector.show_section("scene")
    win.inspector.add_component("Enemy")
    win.doc.patch("x", "scene", pony(win), ["components", "Enemy", "Stats"], first)
    play(win)
    wait(lambda: any("HP 30 Calm 5 True 99" in x for _l, x in win.lines), 15000)
    win.doc.patch("x", "data", first, ["values", "Health"], 7.0)     # прямо во время игры
    wait(lambda: any("HP 7 Calm" in x for _l, x in win.lines), 15000)
    win.play.stop()
    win.workspace.save()
    assert json.loads((tmp_path / first).read_text()) == {"format": 1, "type": "EnemyData", "values": {"Health": 7.0, "Mood": "Calm", "secret": 5, "Stronger": second}}
    win.doc.undo.undo()
    assert win.doc.data["data"][first]["values"]["Health"] == 30
    assert not errors(win), errors(win)


@pytest.mark.parametrize("raw", ["", "[]", "{}", '{"type": 5, "values": {}}', '{"type": "A", "values": []}'])
def test_broken_file_is_refused(tmp_path, raw):
    (tmp_path / "a.pgdata").write_text(raw)
    with pytest.raises(ValueError):
        data_files.load(tmp_path / "a.pgdata")


def test_unknown_class_keeps_values(tmp_path):
    (tmp_path / "a.pgdata").write_text('{"type": "Lost", "values": {"X": 1}}')
    assert data_files.load(tmp_path / "a.pgdata") == {"type": "Lost", "values": {"X": 1}}
