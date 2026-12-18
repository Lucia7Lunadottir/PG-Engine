"""Переводы игры: таблица CSV, окно «Языки», поле ключа, игра. Подробности движка — LocalizationTests.cs."""
import pytest
from PyQt6.QtCore import Qt

from helpers import run, editors
from pg_editor.core import presets, texts
from test_engine import built, wait
from test_play import errors, game, pause, play                         # noqa: F401
from test_ui import color

CSV = "key,Russian,English\nplay,Играть,Play\nonly,\"Только, да\",\ntwice,а,b\ntwice,в,г\n"


@pytest.fixture
def words(game, tmp_path):                                       # noqa: F811
    (tmp_path / "Data").mkdir()
    (tmp_path / "Data/Main.csv").write_text(CSV, encoding="utf-8")
    (tmp_path / "Data/other.csv").write_text("name,age\nx,1\n", encoding="utf-8")
    game.languages._load()
    return game


def cells(win):
    """Строки открытой таблицы, как их получает окно «Языки»."""
    return [list(row) for row in win.texts.state()["rows"]]


# --- файл -------------------------------------------------------------------------------
@pytest.mark.parametrize("text,expected", [
    ("key,Russian\na,Привет, мир\n", "Привет, мир"), ("key,Russian\r\na,\"раз, два,\"\"три\"\"\"\r\n", "раз, два,\"три\""),
    ("﻿key,Russian\na,\"две\nстроки\"\n", "две\nстроки"), ("key\tRussian\na\tПривет,мир\n", "Привет,мир")])
def test_tables_are_read_and_written_the_same(text, expected):
    table = texts.parse(text)
    assert table["rows"] == (("a", expected),) and texts.parse(texts.write(table)) == table


def test_other_tables_are_not_ours(words):
    assert list(words.doc.data["texts"]) == ["Data/Main.csv"] and texts.parse("") is None


# --- окно --------------------------------------------------------------------------------
def test_cells_are_edited_and_undone(words):
    """Правка ячейки — одна отмена. Поиск и фильтр окно делает само: их проверяет TextsTests на C#."""
    panel = words.texts
    state = panel.state()
    assert cells(words)[0] == ["play", "Играть", "Play"] and state["languages"] == ["Russian", "English"]
    assert state["twice"] == ["twice"] and state["tables"] == [["Data/Main.csv", "Main"]]          # other.csv — не таблица переводов
    assert run(words, "texts_put", row=0, column=2, value="Start")
    assert cells(words)[0][2] == "Start"
    words.doc.undo.undo()
    assert cells(words)[0][2] == "Play"
    assert not run(words, "texts_put", row=0, column=0, value="  ")                               # ключ пустым не бывает
    assert not run(words, "texts_put", row=99, column=1, value="x")                               # нет такой строки


def test_long_text_is_edited_aside_in_one_undo(words):
    panel = words.texts
    panel.show_key("only")
    assert panel.state()["row"] == 1
    for text in ("Y", "Yes", "Yes\nindeed"):                        # так окно шлёт каждую букву из поля справа
        run(words, "texts_put", row=1, column=2, value=text, merge="text1.2")
    assert words.doc.data["texts"]["Data/Main.csv"]["rows"][1][2] == "Yes\nindeed"
    words.doc.undo.undo()
    assert words.doc.data["texts"]["Data/Main.csv"]["rows"][1][2] == ""


def test_keys_and_languages(words):
    panel = words.texts
    before = panel.state()["revealed"]
    run(words, "texts_new_key", name="new")
    assert cells(words)[-1] == ["new", "", ""] and panel.row == 4 and panel.state()["revealed"] == before + 1      # окно прокрутит к новому ключу
    run(words, "texts_new_language", name="German")
    assert panel.state()["languages"] == ["Russian", "English", "German"] and "German" in panel.state()["preview"]
    run(words, "texts_remove_language", name="Russian")
    assert cells(words)[0] == ["play", "Play", ""]
    run(words, "texts_remove", rows=[2, 3])
    assert [cell[0] for cell in cells(words)] == ["play", "only", "new"]
    with pytest.raises(ValueError):
        run(words, "texts_remove_language", name="Klingon")


@built
def test_languages_window_edits_the_table(words):
    """Окно «Языки» — на C# (engine/src/PG.Editor/Texts). Здесь — оно в редакторе: таблица, поиск, правка в ячейке,
    длинный текст справа с переносом строки, новый ключ."""
    import os
    win = words
    name = "builtin:texts"
    wait(lambda: name in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views[name]
    win.resize(1400, 900)
    win.show()
    dock = win.docks["texts"]
    dock.setFloating(True)                                       # повыше, чем вкладка внизу: справа видны поля обоих языков
    dock.resize(1300, 520)
    dock.show()
    seen = lambda: [draw["text"] for draw in view.picture.draws if draw.get("text")]       # noqa: E731
    row = lambda row_index: win.doc.data["texts"]["Data/Main.csv"]["rows"][row_index]             # noqa: E731

    def mouse(at, times=1):
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})
        for _ in range(times):
            view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": True})
            view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": False})

    def middle(text):
        box = next(draw["box"] for draw in view.picture.draws if draw.get("text") == text)
        return box[0] + box[2] / 2, box[1] + box[3] / 2

    def typed(text):
        for letter in text:
            view.said.emit({"type": "text", "text": letter})
    wait(lambda: {"Играть", "Play", "Russian", "English", "Только, да"} <= set(seen()), 30000)
    assert any("Ключей: 4" in text and "Без перевода: 1" in text for text in seen())
    mouse(middle("Play"), times=2)                               # двойной щелчок — правка в ячейке
    wait(lambda: view.keys.typing, 20000)
    typed("!")
    view.said.emit({"type": "key", "key": "Enter"})
    wait(lambda: row(0)[2] == "Play!", 20000)
    mouse(middle("only"))                                        # выбрала строку — справа её переводы
    wait(lambda: win.texts.row == 1, 20000)
    pause(300)
    title = max((draw["box"] for draw in view.picture.draws if draw.get("text") == "English"), key=lambda box: box[0])      # подпись поля справа
    mouse((title[0] + 30, title[1] + 40))                        # многострочное поле под ней
    wait(lambda: view.keys.typing, 20000)
    typed("Yes")
    view.said.emit({"type": "key", "key": "Enter"})              # в поле справа Enter — новая строка
    typed("indeed")
    wait(lambda: row(1)[2] == "Yes\nindeed", 20000)
    view.said.emit({"type": "key", "key": "Escape"})
    wait(lambda: any("Yes ⏎ indeed" in text for text in seen()), 20000)       # в таблице перенос показан значком
    wait(lambda: not win.extensions.busy, 20000)
    win.doc.undo.undo()
    assert row(1)[2] == ""                                       # всё, что напечатали в поле, — одна отмена
    if os.environ.get("PG_SHOT"):
        pause(400)
        dock.grab().save(os.environ["PG_SHOT"])
    assert not errors(win), errors(win)


# --- сохранение ----------------------------------------------------------------------------
def test_saved_and_foreign_edit_is_not_lost(words, tmp_path):
    file, panel = tmp_path / "Data/Main.csv", words.texts
    words.languages.save()
    assert file.read_text(encoding="utf-8") == CSV                  # не трогали — не переписали
    run(words, "texts_put", row=0, column=2, value="Start")
    words.languages.save()
    assert "play,Играть,Start" in file.read_text(encoding="utf-8")
    file.write_text("key,Russian,English\nplay,Играть,Excel\n", encoding="utf-8")
    words.languages.look_at_disk()
    assert cells(words) == [["play", "Играть", "Excel"]]
    run(words, "texts_put", row=0, column=2, value="Mine")
    file.write_text("key,Russian,English\nplay,Играть,Foreign\n", encoding="utf-8")
    words.languages.look_at_disk()
    words.languages.save()
    assert "Foreign" in file.read_text(encoding="utf-8") and any("Mine" in path.read_text(encoding="utf-8") for path in (tmp_path / "Data").glob("Main (*"))


def test_new_table_and_key_from_field(game, tmp_path):            # noqa: F811
    game.languages.create("menu.start")
    assert [cell[0] for cell in cells(game)] == ["menu.start"]
    game.languages.save()
    assert (tmp_path / "Localization/Main.csv").read_text(encoding="utf-8").startswith("key,Russian,English\nmenu.start,")


# --- поле -------------------------------------------------------------------------------------
def test_key_field_shows_translation_and_searches(words):
    item = presets.create(words.doc, "ui_text")
    words.inspector.add_component("LocalizeText")
    editor = next(field_editor for path, field_editor in editors(words) if path[-1] == "Key")
    editor.pick()
    editor.picker.search.setText("игра")                            # нашёлся по переводу
    assert editor.picker.list.currentItem().data(Qt.ItemDataRole.UserRole) == ("play", False)
    editor.picker._choose(editor.picker.list.currentItem())
    assert words.doc.data["scene"][item]["components"]["LocalizeText"]["Key"] == "play"
    editor = next(field_editor for path, field_editor in editors(words) if path[-1] == "Key")
    assert editor.about.text() == "Играть"
    words.languages._preview("English")
    editor = next(field_editor for path, field_editor in editors(words) if path[-1] == "Key")
    assert editor.about.text() == "Play"


@built
def test_canvas_shows_translation(words):
    presets.create(words.doc, "ui_text")
    words.inspector.add_component("LocalizeText")
    item = words.doc.selection["scene"][0]
    words.doc.patch("x", "scene", item, ["components", "LocalizeText", "Key"], "play")
    words.languages._preview("English")
    wait(lambda: any(draw["text"] == "Play" for draw in words.ui_page.model.draws), 10000)
    words.languages._preview("Russian")
    wait(lambda: any(draw["text"] == "Играть" for draw in words.ui_page.model.draws), 10000)
    assert any(draw["text"] == "Играть" for draw in words.ui_page.model.draws)


@built
def test_game_switches_language(words, tmp_path):
    """Красный объект только на русском, зелёный только на английском; код меняет язык."""
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Tell.cs").write_text("""public partial struct Tell : IComponent { int n; void Update(in Transform t) { n++;
        if (n == 5) Console.WriteLine("A " + Localization.Get("play")); if (n == 40) Localization.SetLanguage("English"); if (n == 45) Console.WriteLine("B " + Localization.Get("play") + Localization.Get("only")); } }""", encoding="utf-8")
    words.play.build()
    wait(lambda: not words.play.building, 60000)
    assert not errors(words), errors(words)
    presets.create(words.doc, "cube")
    words.inspector.add_component("Tell")
    for language, shade, x in (("Russian", "#ff0000", -300.0), ("English", "#00ff00", 300.0)):
        words.doc.select("scene", [])                               # иначе вторая картинка легла бы внутрь первой
        item = presets.create(words.doc, "ui_image")
        words.inspector.add_component("LanguageOnly")
        words.doc.patch("x", "scene", item, ["components", "LanguageOnly", "Languages"], language)
        words.doc.patch("x", "scene", item, ["components", "Image", "Color"], shade)
        words.doc.patch("x", "scene", item, ["components", "RectTransform", "AnchorMax"], [1.0, 1.0])
        words.doc.patch("x", "scene", item, ["components", "RectTransform", "AnchorMin"], [0.0, 0.0])
    words.languages._preview("Russian")
    play(words)
    wait(lambda: any(x.startswith("B ") for _l, x in words.lines), 20000)
    lines = [x for _l, x in words.lines]
    assert "A Играть" in lines and "B PlayТолько, да" in lines and not errors(words), lines
    wait(lambda: color(words.game_view, .5, .5).green() > 150 and color(words.game_view, .5, .5).red() < 90, 5000)
    assert color(words.game_view, .5, .5).green() > 150, color(words.game_view, .5, .5).name()
