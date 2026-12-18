"""Окно «Настройки» — на C# (engine/src/PG.Editor/Settings), показано виджетами редактора, как «Свойства». Здесь — оно в редакторе:
страницы слева, поля справа правят файл проекта и сцену, поиск сужает список, на странице «Управление» стоит само окно.
Что редактор отдаёт окну — test_settings.py; поиск и виды страниц — SettingsTests на C#."""
import os

from PyQt6.QtWidgets import QComboBox, QLineEdit, QPushButton

from pg_editor.core import project_settings
from pg_editor.panels.extensions.widget_view import WidgetView
from test_engine import built, wait
from test_play import errors, game, pause  # noqa: F401

VIEW = "builtin:settings"


def press(view, text):
    button = view.widget_of(text)
    assert isinstance(button, QPushButton), text
    button.click()


@built
def test_settings_window_shows_pages_and_edits(game):     # noqa: F811
    win = game
    link = win.settings_window.open("Quality")
    windows = win.extensions.windows
    view, dialog = windows.views[VIEW], windows.dialogs["settings"]
    assert isinstance(view, WidgetView) and dialog.isVisible()
    wait(lambda: view.widget_of("Shadows", "select") is not None, 30000)
    seen = view.texts()
    assert {"Проект", "Игра: название, значок, версия", "Качество картинки", "Управление", "Слои и теги"} <= set(seen)       # страницы слева, по группам
    project = win.workspace.project
    shadows = view.widget_of("Shadows", "select")                 # поле — тот же виджет, что в «Свойствах»
    assert isinstance(shadows, QComboBox)
    count = win.doc.undo.count()
    shadows.activated.emit(shadows.findData("Off"))
    wait(lambda: project_settings.load(project)["Quality"]["Shadows"] == "Off", 20000)
    assert win.doc.undo.count() == count                         # настройка проекта — не правка сцены
    press(view, "Картинка: SSR, свечение, цвет")                # страница сцены
    wait(lambda: link.page == "PostProcessing", 20000)
    search = next(made_widget.widget for made_widget in view.made.values() if made_widget.kind == "line" and isinstance(made_widget.widget, QLineEdit) and "pg-live" in made_widget.node.get("c", ()))
    search.setText("геймпад")                                    # поиск: по букве, как печатают
    search.textEdited.emit("геймпад")
    wait(lambda: link.page == "input" and windows.embedded.names, 20000)      # открытая страница пропала из найденных — открылась найденная
    inside = windows.views[next(iter(windows.embedded.names))]
    wait(lambda: any(draw.get("text") == "Jump" for draw in inside.picture.draws), 30000)      # на странице — само окно «Управление»
    if os.environ.get("PG_SHOT"):
        pause(600)
        dialog.grab().save(os.environ["PG_SHOT"].replace(".png", "_input.png"))
    search.setText("")
    search.textEdited.emit("")
    win.settings_window.open("Quality")
    wait(lambda: view.widget_of("Shadows", "select") is not None and not windows.embedded.names, 20000)
    if os.environ.get("PG_SHOT"):
        pause(600)
        dialog.grab().save(os.environ["PG_SHOT"])
    # её снимок 15.12: на странице, где полей мало («Игра»), они растягивались на всю высоту окна
    win.settings_window.open("Game")
    wait(lambda: view.widget_of("Company") is not None and view.widget_of("Name") is not None, 20000)
    pause(300)
    top = lambda text: view.widget_of(text).mapTo(view, view.widget_of(text).rect().topLeft()).y()      # noqa: E731
    assert 0 < top("Company") - top("Name") < 60 and 0 < top("Version") - top("Company") < 60, (top("Name"), top("Company"), top("Version"))
    if os.environ.get("PG_SHOT"):
        dialog.grab().save(os.environ["PG_SHOT"].replace(".png", "_game.png"))
    assert not errors(win), errors(win)
