"""engine/tools/one_per_line.py: разносит плотные строки C#, но не трогает то, что поменяло бы смысл."""
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "engine/tools"))
from one_per_line import rewrite, split_condition, split_line      # noqa: E402

PAD = " // " + "x" * 100


def test_initializer_goes_one_field_per_line():
    line = '            Gpu = gpu, Rate = burst ? 0 : Math.Clamp(c.Float("Rate", 50), 0, most), Loop = c.Bool("Loop, yes", true),'
    assert split_line(line) == ["            Gpu = gpu,", '            Rate = burst ? 0 : Math.Clamp(c.Float("Rate", 50), 0, most),',
                                '            Loop = c.Bool("Loop, yes", true),']


@pytest.mark.parametrize("line", [
    "        Foo(a, b, c, d, e, f, g, h, i, j, k, l, m, n, o, p, q, r, s, t, u, v, w, x, y, z, aa, bb, cc, dd, ee, ff, gg),",     # не присваивания
    '        A = 1, B = 2, C = "x" // комментарий',                                   # комментарий в конце
    "        A = Call(1,",                                                            # скобка не закрыта: продолжение ниже
    "        A == 1, B = 2, C = 3,",                                                  # сравнение, а не присваивание
    "        A = x => x, B = 2,",                                                     # коротко и всего два
])
def test_lines_it_must_not_touch(line):
    assert split_line(line) is None


def test_condition_moves_its_action_down():
    line = '            if (record.Components.TryGetValue("Terrain", out var land) && lands.GridOf(entity) is { } grid) AddLand(grid, world, to);'
    assert split_condition(line) == ['            if (record.Components.TryGetValue("Terrain", out var land) && lands.GridOf(entity) is { } grid)',
                                     "                AddLand(grid, world, to);"]
    assert split_condition("        if (a) { b(); }" + PAD) is None             # с фигурными скобками — уже как надо
    assert split_condition("        if (a) b();") is None                       # короткое — оставить


def test_whole_file_changes_only_layout():
    text = "class A\n{\n    void F()\n    {\n        var s = new S { A = 1, B = 2, C = 3 };\n        X = 1, Y = 2, Z = 3,\n    }\n}\n"
    new, split = rewrite(text)
    assert split == 1 and "        X = 1,\n        Y = 2,\n        Z = 3," in new
    assert "new S { A = 1, B = 2, C = 3 }" in new                              # однострочный инициализатор внутри выражения — как был
