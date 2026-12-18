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
    assert [project.path for project in ProjectList(store).sorted()] == [one, two]
    projects.remove(two)
    assert [item.path for item in ProjectList(store).items] == [one]
    store.write_text("junk")
    assert ProjectList(store).items == []


def test_double_click_opens_and_missing_folder_is_not_offered(tmp_path):
    here, gone = tmp_path / "Here", tmp_path / "Gone"
    here.mkdir()
    projects = ProjectList(tmp_path / "projects.json")
    projects.touch(gone)
    projects.touch(here)
    launcher = Launcher(projects)
    rows = launcher.table.rows.projects
    assert [row.name for row in rows] == ["Here", "Gone"] and not rows[1].exists
    launcher.search.setText("gone")
    assert len(launcher.table.rows.projects) == 1 and launcher.current() is None
    launcher.table.opened.emit(launcher.table.rows.projects[0])          # папки нет — не открывается
    assert launcher.result() != Launcher.DialogCode.Accepted
    launcher.search.setText("")
    launcher.table.opened.emit(launcher.table.rows.projects[0])
    assert launcher.result() == Launcher.DialogCode.Accepted and launcher.chosen == str(here) and not launcher.fresh


def test_starred_projects_stay_on_top(tmp_path):
    """Её 10.12 «лаунчер как Equestria Unity»: звёздочка — проект в избранных, они сверху, и это помнится."""
    store = tmp_path / "projects.json"
    projects = ProjectList(store)
    for name in ("Old", "New"):
        (tmp_path / name).mkdir()
        projects.touch(tmp_path / name)
    launcher = Launcher(projects)
    old = next(project for project in launcher.table.rows.projects if project.name == "Old")
    launcher.table.starred.emit(old)
    assert [project.name for project in launcher.table.rows.projects] == ["Old", "New"] and ProjectList(store).sorted()[0].starred
    projects.touch(tmp_path / "Old")
    assert ProjectList(store).sorted()[0].starred                # открыли снова — звёздочка осталась


def test_new_project_page_makes_folder_with_template(tmp_path):
    """«Новый проект»: шаблон карточкой, название и место; занятую папку не предлагает."""
    launcher = Launcher(ProjectList(tmp_path / "projects.json"))
    launcher.list.new_wanted.emit()
    page = launcher.maker
    assert launcher.pages.currentWidget() is page and launcher.nav["new"].isChecked()
    page.place.setText(str(tmp_path))
    (tmp_path / "Busy").mkdir()
    (tmp_path / "Busy/file.txt").write_text("x")
    page.name.setText("Busy")
    assert not page.create.isEnabled()
    page.name.setText("Pony Game")
    page.cards["empty"].click()
    page.create.click()
    assert launcher.chosen == str(tmp_path / "Pony Game") and launcher.fresh == "empty" and (tmp_path / "Pony Game").is_dir()


def test_templates_give_different_first_scenes():
    from pg_editor.core import presets
    from pg_editor.core.document import Document
    doc = Document()
    full, empty = (presets.starter(doc, template)["scene"] for template in ("3d", "empty"))
    assert len(full) == 5 and len(empty) == 3


def test_rows_say_when_project_was_opened():
    from pg_editor.launcher.rows import ago
    assert ago(1000, now=1030) == "только что" and ago(1000, now=1000 + 300) == "5 мин назад" and ago(0) == ""
