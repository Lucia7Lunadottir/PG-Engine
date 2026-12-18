"""Примеры из docs/PROGRAMMING.md — настоящие скрипты: собираются, и их компоненты появляются в «Добавить компонент».
Поменялся движок так, что пример больше не верен, — этот тест падает, а не она."""
import re
from pathlib import Path

from pg_editor.core import schema
from test_engine import built, wait
from test_play import build, errors, game          # noqa: F401

GUIDE = Path(__file__).resolve().parents[2] / "docs/PROGRAMMING.md"


def examples():
    return re.findall(r"```csharp\n(.*?)```", GUIDE.read_text(encoding="utf-8"), re.S)


def test_guide_has_examples():
    found = examples()
    assert len(found) >= 10
    assert all("IComponent" in code or "[System]" in code or "IJobFor" in code for code in found)


@built
def test_every_example_builds(game, tmp_path):                  # noqa: F811
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    for index, code in enumerate(examples()):
        (tmp_path / f"Scripts/Guide{index}.cs").write_text(code, encoding="utf-8")
    build(win)
    assert not errors(win), errors(win)
    made = re.findall(r"public partial struct (\w+) : IComponent", "".join(examples()))
    wait(lambda: all(name in schema.COMPONENTS for name in made), 20000)
