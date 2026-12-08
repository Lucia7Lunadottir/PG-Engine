"""Переводы игры: таблица CSV, окно «Языки», поле ключа, игра. Подробности движка — LocalizationTests.cs."""
import pytest
from PyQt6.QtCore import Qt

from pg_editor.core import presets, texts
from test_engine import built, wait
from test_play import errors, game, play                         # noqa: F401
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
    m = win.texts.model
    return [[m.data(m.index(y, x)) for x in range(m.columnCount())] for y in range(m.rowCount())]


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
def test_search_filter_and_undo(words):
    panel = words.texts
    assert cells(words)[0] == ["play", "Играть", "Play"] and panel.model.headerData(2, Qt.Orientation.Horizontal) == "English"
    panel.search.setText("только")
    assert [r[0] for r in cells(words)] == ["only"]
    panel.search.clear()
    for n, expected in ((1, ["only"]), (2, ["twice", "twice"]), (0, ["play", "only", "twice", "twice"])):
        panel.filter.setCurrentIndex(n)
        panel._filter(n)
        assert [r[0] for r in cells(words)] == expected
    assert panel.model.setData(panel.model.index(0, 2), "Start")
    assert cells(words)[0][2] == "Start"
    words.doc.undo.undo()
    assert cells(words)[0][2] == "Play"


def test_long_text_is_edited_aside_in_one_undo(words):
    panel = words.texts
    panel.show_key("only")
    box = panel.side.boxes[1]
    for text in ("Y", "Yes", "Yes\nindeed"):
        box.setPlainText(text)
    assert words.doc.data["texts"]["Data/Main.csv"]["rows"][1][2] == "Yes\nindeed" and panel.side.boxes[1] is box
    words.doc.undo.undo()
    assert words.doc.data["texts"]["Data/Main.csv"]["rows"][1][2] == ""
    assert box.toPlainText() == ""


def test_keys_and_languages(words):
    panel = words.texts
    panel.create_key("new")
    assert cells(words)[-1] == ["new", "", ""] and panel.row == 4
    panel._edit(texts.with_language(panel.model.table, "German"))
    assert panel.model.columnCount() == 4 and "German" in [panel.preview.itemData(i) for i in range(panel.preview.count())]
    panel._edit(texts.without_language(panel.model.table, "Russian"))
    assert cells(words)[0] == ["play", "Play", ""]
    panel.remove({2, 3})
    assert [r[0] for r in cells(words)] == ["play", "only", "new"]


# --- сохранение ----------------------------------------------------------------------------
def test_saved_and_foreign_edit_is_not_lost(words, tmp_path):
    file, panel = tmp_path / "Data/Main.csv", words.texts
    words.languages.save()
    assert file.read_text(encoding="utf-8") == CSV                  # не трогали — не переписали
    panel.model.setData(panel.model.index(0, 2), "Start")
    words.languages.save()
    assert "play,Играть,Start" in file.read_text(encoding="utf-8")
    file.write_text("key,Russian,English\nplay,Играть,Excel\n", encoding="utf-8")
    words.languages.look_at_disk()
    assert cells(words) == [["play", "Играть", "Excel"]]
    panel.model.setData(panel.model.index(0, 2), "Mine")
    file.write_text("key,Russian,English\nplay,Играть,Foreign\n", encoding="utf-8")
    words.languages.look_at_disk()
    words.languages.save()
    assert "Foreign" in file.read_text(encoding="utf-8") and any("Mine" in p.read_text(encoding="utf-8") for p in (tmp_path / "Data").glob("Main (*"))


def test_new_table_and_key_from_field(game, tmp_path):            # noqa: F811
    game.languages.create("menu.start")
    assert [r[0] for r in cells(game)] == ["menu.start"]
    game.languages.save()
    assert (tmp_path / "Localization/Main.csv").read_text(encoding="utf-8").startswith("key,Russian,English\nmenu.start,")


# --- поле -------------------------------------------------------------------------------------
def test_key_field_shows_translation_and_searches(words):
    item = presets.create(words.doc, "ui_text")
    words.inspector.add_component("LocalizeText")
    editor = next(e for p, e in words.inspector.editors if p[-1] == "Key")
    editor.pick()
    editor.picker.search.setText("игра")                            # нашёлся по переводу
    assert editor.picker.list.currentItem().data(Qt.ItemDataRole.UserRole) == ("play", False)
    editor.picker._choose(editor.picker.list.currentItem())
    assert words.doc.data["scene"][item]["components"]["LocalizeText"]["Key"] == "play"
    editor = next(e for p, e in words.inspector.editors if p[-1] == "Key")
    assert editor.about.text() == "Играть"
    words.languages._preview("English")
    editor = next(e for p, e in words.inspector.editors if p[-1] == "Key")
    assert editor.about.text() == "Play"


@built
def test_canvas_shows_translation(words):
    presets.create(words.doc, "ui_text")
    words.inspector.add_component("LocalizeText")
    item = words.doc.selection["scene"][0]
    words.doc.patch("x", "scene", item, ["components", "LocalizeText", "Key"], "play")
    words.languages._preview("English")
    wait(lambda: any(d["text"] == "Play" for d in words.ui_page.model.draws), 10000)
    words.languages._preview("Russian")
    wait(lambda: any(d["text"] == "Играть" for d in words.ui_page.model.draws), 10000)
    assert any(d["text"] == "Играть" for d in words.ui_page.model.draws)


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
