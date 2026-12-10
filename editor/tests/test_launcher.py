"""Лаунчер: список проектов перед редактором (её просьба 10.12)."""
from pg_editor.core import layout
from pg_editor.launcher.projects import ProjectList
from pg_editor.launcher.window import Launcher


def test_list_keeps_roots_newest_first_and_survives_junk(tmp_path):
    one, two = tmp_path / "One", tmp_path / "Two"
    layout.prepare(one)
    two.mkdir()
    store = tmp_path / "projects.json"
    projects = ProjectList(store)
    projects.touch(one / "Assets")                               # выбрали Assets — в списке корень
    projects.touch(two)
    projects.touch(one)
    assert [p.path for p in ProjectList(store).sorted()] == [one, two]
    projects.remove(two)
    assert [p.path for p in ProjectList(store).items] == [one]
    store.write_text("junk")
    assert ProjectList(store).items == []


def test_double_click_opens_and_missing_folder_is_not_offered(tmp_path):
    here, gone = tmp_path / "Here", tmp_path / "Gone"
    here.mkdir()
    projects = ProjectList(tmp_path / "projects.json")
    projects.touch(gone)
    projects.touch(here)
    launcher = Launcher(projects)
    items = [launcher.table.topLevelItem(i) for i in range(launcher.table.topLevelItemCount())]
    assert [i.text(0) for i in items] == ["Here", "Gone"] and items[1].isDisabled()
    launcher.search.setText("gone")
    assert launcher.table.topLevelItemCount() == 1 and launcher.current() is None
    launcher.search.setText("")
    item = launcher.table.topLevelItem(0)
    launcher.table.itemDoubleClicked.emit(item, 0)
    assert launcher.result() == Launcher.DialogCode.Accepted and launcher.chosen == str(here) and not launcher.fresh
