"""Её 14.12 про Timeline: «нет кнопок создания клипа, нет контекстного меню, нет видимости Blend… не выглядит как Unity Timeline».
Кнопки в шапке дорожки и на полоске, меню правой кнопкой, разрез и дублирование, Override-дорожка, замок, переходы на перекрытии."""
import json

from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QMouseEvent
from PyQt6.QtWidgets import QApplication

from pg_editor.core import presets
from pg_editor.core.anim import timeline_ops as ops
from pg_editor.core.anim.timeline_model import TimelineModel
from pg_editor.widgets.timeline_view import NAMES, ROW, RULER


def press(view, point):
    for kind in (QMouseEvent.Type.MouseButtonPress, QMouseEvent.Type.MouseButtonRelease):
        held = Qt.MouseButton.NoButton if kind == QMouseEvent.Type.MouseButtonRelease else Qt.MouseButton.LeftButton
        QApplication.sendEvent(view, QMouseEvent(kind, point, point, Qt.MouseButton.LeftButton, held, Qt.KeyboardModifier.NoModifier))


def opened(win, tmp_path):
    win.workspace.make_project(tmp_path)
    box = presets.create(win.doc, "cube")
    win.files.timeline_requested.emit(str(tmp_path))
    win.timeline.view.resize(1100, 300)
    return win.timeline, win.timeline.view, next(tmp_path.glob("*.pgtimeline")), box


def names(menu):
    return ["-" if a.isSeparator() else a.text() for a in menu.actions()]


def test_buttons_make_clips_and_switch_tracks(win, tmp_path):
    panel, view, path, _box = opened(win, tmp_path)
    asked = []
    view.add_track_wanted.disconnect()                            # настоящее меню ждало бы выбора
    view.add_track_wanted.connect(asked.append)
    press(view, view.add_track_box().center())                    # «＋» в углу просит меню дорожек
    assert len(asked) == 1 and len(names(panel.menus.tracks())) == 10
    panel.add_track("Animation")
    panel.scrub(2.0)
    press(view, view.button_box(0, "add").center())               # «＋» в шапке дорожки — клип на бегунке
    assert [c["start"] for c in panel.model.tracks[0]["clips"]] == [2.0]
    panel.scrub(5.0)
    panel.add_clip.click()                                        # «＋ Клип» на полоске — на выбранной дорожке, на бегунке
    assert sorted(c["start"] for c in panel.model.tracks[0]["clips"]) == [2.0, 5.0]
    press(view, view.button_box(0, "muted").center())             # глаз
    assert json.loads(path.read_text())["tracks"][0]["muted"] is True
    press(view, view.button_box(0, "locked").center())            # замок: клипы не добавить, не сдвинуть, не удалить
    assert panel.model.tracks[0]["locked"] is True
    press(view, view.button_box(0, "add").center())
    panel.add_clip.click()
    panel.actions.split_item(0, 0)
    assert len(panel.model.tracks[0]["clips"]) == 2
    y, x = RULER + ROW / 2, NAMES + 2.5 * view.scale
    for kind, at in ((QMouseEvent.Type.MouseButtonPress, x), (QMouseEvent.Type.MouseMove, x + 200), (QMouseEvent.Type.MouseButtonRelease, x + 200)):
        held = Qt.MouseButton.NoButton if kind == QMouseEvent.Type.MouseButtonRelease else Qt.MouseButton.LeftButton
        QApplication.sendEvent(view, QMouseEvent(kind, QPointF(at, y), QPointF(at, y), Qt.MouseButton.LeftButton, held, Qt.KeyboardModifier.NoModifier))
    assert sorted(c["start"] for c in panel.model.tracks[0]["clips"]) == [2.0, 5.0]


def test_context_menus(win, tmp_path):
    panel, _view, _path, _box = opened(win, tmp_path)
    assert len(names(panel.menus.build(-1, -1, 0.0))) == 10         # пустое место: виды дорожек
    panel.add_track("Animation")
    panel.actions.add_item(0, 1.0)
    panel.scrub(2.0)                                              # бегунок внутри клипа (1…3)
    clip = names(panel.menus.build(0, 0, 2.0))
    assert clip[:3] == ["Дублировать (Ctrl+D)", "Разрезать по бегунку (S)", "Удалить (Delete)"]
    assert "Добавить клип здесь" in clip and "Добавить Override-дорожку" in clip and "Удалить дорожку" in clip
    track = names(panel.menus.build(0, -1, 6.0))
    assert track[0] == "Добавить клип здесь" and "Выключить дорожку" in track and "Закрыть на замок" in track
    panel.scrub(8.0)                                              # бегунок вне клипа — резать нечего
    split = next(a for a in panel.menus.build(0, 0, 8.0).actions() if a.text().startswith("Разрезать"))
    assert not split.isEnabled()
    next(a for a in panel.menus.build(0, -1, 6.0).actions() if a.text() == "Добавить клип здесь").trigger()
    assert sorted(c["start"] for c in panel.model.tracks[0]["clips"]) == [1.0, 6.0]
    next(a for a in panel.menus.build(0, -1, 0).actions() if a.text() == "Добавить Override-дорожку").trigger()
    over = panel.model.tracks[1]
    assert over["override"] is True and over["target"] == panel.model.tracks[0]["target"] and over["type"] == "Animation"
    assert "Добавить Override-дорожку" not in names(panel.menus.build(1, -1, 0))      # у Override своей Override нет


def test_split_duplicate_and_track_order(win, tmp_path):
    panel, _view, path, _box = opened(win, tmp_path)
    panel.add_track("Animation")
    panel.add_track("Audio")
    panel.actions.add_item(0, 1.0)
    panel._edit(0, 0, "offset", 0.5)
    panel._edit(0, 0, "blendOut", 0.4)
    panel.scrub(1.8)
    panel.actions.split_item(0, 0)                                # S
    left, right = sorted(panel.model.tracks[0]["clips"], key=lambda c: c["start"])
    assert (left["start"], left["length"]) == (1.0, 0.8) and (right["start"], right["length"]) == (1.8, 1.2)
    assert right["offset"] == 1.3 and "blendOut" not in left      # правая часть продолжает с того же места анимации
    panel.undo()
    assert len(panel.model.tracks[0]["clips"]) == 1               # разрез — один шаг отмены
    panel.actions.duplicate_item(0, 0)                            # Ctrl+D: копия сразу за клипом
    assert sorted(c["start"] for c in panel.model.tracks[0]["clips"]) == [1.0, 3.0]
    panel.actions.move_track(0, 1)
    assert [t["type"] for t in json.loads(path.read_text())["tracks"]] == ["Audio", "Animation"]
    panel.actions.duplicate_track(1)
    tracks = panel.model.tracks
    assert len(tracks) == 3 and tracks[2]["id"] != tracks[1]["id"] and len(tracks[2]["clips"]) == 2


def test_blend_is_seen_where_clips_overlap():
    model = TimelineModel({"format": 1, "tracks": [{"id": "a", "type": "Animation", "clips": [
        {"start": 3.0, "length": 2.0}, {"start": 0.0, "length": 4.0, "blendIn": 0.5}, {"start": 6.0, "length": 1.0, "blendOut": 0.3}]}]})
    fades = ops.blends(model.tracks[0])
    assert fades[1] == (0.5, 1.0)                                 # свой blendIn; уход — на перекрытие с соседом (3…4)
    assert fades[0] == (1.0, 0.0)                                 # сосед появляется на том же перекрытии
    assert fades[2] == (0.0, 0.3)                                 # отдельный клип — только своё
    assert ops.blends({"type": "Signal", "signals": [{"time": 1}]}) == []


def test_window_draws_without_errors(win, tmp_path):
    panel, view, _path, box = opened(win, tmp_path)
    for kind in ("Animation", "Audio", "Tween", "Property", "Signal", "Text"):
        panel.add_track(kind)
        panel.actions.add_item(len(panel.model.tracks) - 1, 1.0)
    panel.actions.add_item(0, 2.0)                                # перекрытие двух клипов
    panel.actions.add_override(0)
    panel.actions.toggle_flag(1, "muted")
    assert view.name_of(box) == "Cube"                            # в шапке дорожки — имя её объекта
    image = view.grab().toImage()
    assert image.width() > NAMES and image.pixelColor(NAMES + 5, RULER + 5) != image.pixelColor(NAMES // 2, RULER + ROW // 2)


def test_clip_has_its_own_blend_curves(win, tmp_path):
    """«Override кривые»: у клипа своя кривая появления и ухода вместо плавной движка; лента рисует именно её."""
    from pg_editor.core.anim.timeline_model import item_fields
    panel, view, path, _box = opened(win, tmp_path)
    panel.add_track("Animation")
    panel.actions.add_item(0, 1.0)
    fields = {f.name: f for f in item_fields("Animation")}
    assert fields["blendInCurve"].default == "Auto" and "OutCubic" in fields["blendInCurve"].options
    panel._edit(0, 0, "blendIn", 1.0)
    clip = panel.model.tracks[0]["clips"][0]
    assert abs(view.curve_of(clip, "blendInCurve")(.25) - .15625) < 1e-3      # плавная движка: 3x² − 2x³
    panel._edit(0, 0, "blendInCurve", "Linear")
    assert json.loads(path.read_text())["tracks"][0]["clips"][0]["blendInCurve"] == "Linear"
    assert abs(view.curve_of(clip, "blendInCurve")(.25) - .25) < 1e-3
    assert abs(view.curve_of(clip, "blendOutCurve")(.5) - .5) < 1e-3           # у ухода своей нет — плавная
    view.grab()                                                                # рисуется без ошибок


def test_blend_curve_table_matches_the_engine(tmp_path):
    """Таблица кривых в редакторе — та, что считает движок. Поменяли кривые и не пересобрали — тест скажет."""
    import subprocess
    from pg_editor.engine import process
    from test_engine import built
    if not process.HOST.exists():
        return
    fresh = tmp_path / "curves.json"
    done = subprocess.run(["dotnet", str(process.HOST), "--blend-curves", str(fresh)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    assert json.loads(fresh.read_text()) == json.loads(ops.CURVE_TABLE.read_text()), "кривые перехода поменялись: пересобери движок"
    assert built is not None


def test_selecting_a_director_shows_its_timeline(win, tmp_path):
    """Её 14.12: «Странно, что выделить Director не показывает Timeline». Выделили объект с Director — окно Timeline
    (если оно на виду) открывает его файл; объект без Director окно не трогает."""
    from pg_editor.core import component_ops
    win.workspace.make_project(tmp_path)
    for name in ("Intro", "Outro"):
        (tmp_path / f"{name}.pgtimeline").write_text(json.dumps({"format": 1, "length": 3, "tracks": []}))
    first, second, plain = (presets.create(win.doc, "empty") for _ in range(3))
    for item, file in ((first, "Intro.pgtimeline"), (second, "Outro.pgtimeline")):
        component_ops.add(win.doc, [item], "Director")
        win.doc.patch("x", "scene", item, ["components", "Director", "Timeline"], file)
    win.doc.select("scene", [])
    panel, link = win.timeline, win.links.timelines
    win.show()
    win.docks["timeline"].show()
    win.docks["timeline"].raise_()
    QApplication.processEvents()
    assert panel.isVisible() and panel.path is None
    win.doc.select("scene", [first])
    assert panel.path == tmp_path / "Intro.pgtimeline" and link.director == first
    win.doc.select("scene", [plain])                              # обычный объект: Timeline остаётся открытым
    assert panel.path == tmp_path / "Intro.pgtimeline"
    win.doc.select("scene", [second])
    assert panel.path == tmp_path / "Outro.pgtimeline" and link.director == second
    win.docks["animation"].raise_()                               # вкладка «Анимация» закрыла окно Timeline — выделение его не трогает
    QApplication.processEvents()
    win.doc.select("scene", [first])
    assert panel.path == tmp_path / "Outro.pgtimeline"
    win.docks["timeline"].raise_()                                # вернулись на вкладку — показывает Timeline выделенного
    QApplication.processEvents()
    assert panel.path == tmp_path / "Intro.pgtimeline"
