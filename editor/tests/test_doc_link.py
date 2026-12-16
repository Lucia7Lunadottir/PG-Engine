"""Документ на C# (её 16.12: «работать без Python», core/doc_link.py): Python-редактор шлёт только разницу записей,
отмена и файл — в C#, а копия у Python остаётся той же, что была бы у прежнего документа."""
import json
import random

import pytest
from PyQt6.QtCore import QObject

from pg_editor.core import doc_link, presets
from pg_editor.core.document import Document
from test_engine import built


def test_delta_keeps_key_order_and_cuts_only_the_changed_piece_of_long_text():
    old = {"a": 1, "b": {"x": "t" * 100000, "y": [1, 2]}, "c": 3}
    new = {"a": 1, "b": {"x": "t" * 50000 + "Z" + "t" * 49999, "y": [1, 2]}, "c": 3.0, "d": None}
    steps = []
    doc_link.delta(old, new, [], steps)
    assert steps == [["cut", ["b", "x"], 50000, 50001, "Z"], ["set", ["c"], 3.0], ["set", ["d"], None]]
    reordered = []
    doc_link.delta({"a": 1, "b": 2}, {"b": 2, "a": 1}, ["p"], reordered)
    assert reordered == [["set", ["p"], {"b": 2, "a": 1}]]                     # порядок ключей другой — целиком
    nothing = []
    doc_link.delta(old, json.loads(json.dumps(old)), [], nothing)
    assert nothing == []


@built
def test_csharp_document_keeps_the_same_copy_undo_and_file(tmp_path, monkeypatch):
    """Те же правки в прежнем документе и в документе на C#: данные, отмена, пачки и файл сцены совпадают."""
    monkeypatch.setattr(doc_link, "ENABLED", True)
    sharp = Document()
    monkeypatch.setattr(doc_link, "ENABLED", False)
    plain = Document()
    assert sharp.link and not plain.link
    rng = random.Random(3)
    from pg_editor.core import document
    for doc in (plain, sharp):
        rng.seed(3)
        ids = iter(f"id{n:010d}" for n in range(1000))           # те же id в обоих документах
        monkeypatch.setattr(document, "new_id", lambda: next(ids))
        monkeypatch.setattr(presets, "new_id", document.new_id)
        land = presets.create(doc, "terrain")
        lamp = presets.create(doc, "lamp")
        bands = ["A" * 3000] * 300
        for n in range(30):
            bands[rng.randrange(300)] = "B" * 3000
            doc.patch("brush", "scene", land, ["components", "Terrain", "Heights"], "2:" + ",".join(bands), merge=("brush", n // 10))
        doc.undo.beginMacro("group")
        doc.patch("x", "scene", lamp, ["name"], "Лампа")
        doc.patch("x", "scene", lamp, ["components", "Transform", "Position"], [1.5, 2, 3])
        doc.undo.endMacro()
        doc.duplicate("dup", "scene", [lamp])
        doc.delete("del", "scene", [lamp])
        doc.undo.undo()
        doc.undo.undo()
        doc.undo.redo()
        doc.save(tmp_path / f"{'c' if doc.link else 'py'}.pgscene")
    assert sharp.data["scene"] == plain.data["scene"]
    assert sharp.undo.count() == plain.undo.count() and sharp.undo.isClean() and plain.undo.isClean()
    assert (tmp_path / "c.pgscene").read_bytes() == (tmp_path / "py.pgscene").read_bytes()
    sharp.load(tmp_path / "py.pgscene")
    assert sharp.data["scene"] == plain.data["scene"] and sharp.undo.count() == 0
    sharp.undo.close()


@built
def test_project_components_are_filled_by_csharp_too(tmp_path, monkeypatch):
    """Компонент из кода её проекта: C# заполняет недостающие поля так же, как Python (schema.PROJECT_RAW)."""
    from pg_editor.core import schema
    schema.set_project_components({"Mover": {"Speed": {"kind": "float", "default": 2.5}, "Clip": {"kind": "asset:AudioClip", "default": "x"},
                                             "Name": {"kind": "str", "default": "go"}}})
    try:
        (tmp_path / "s.pgscene").write_text(json.dumps({"format": 1, "scene": {"m": {"name": "M", "components": {"Mover": {"Speed": "fast"}}}}}))
        monkeypatch.setattr(doc_link, "ENABLED", True)
        sharp = Document()
        monkeypatch.setattr(doc_link, "ENABLED", False)
        plain = Document()
        sharp.load(tmp_path / "s.pgscene")
        plain.load(tmp_path / "s.pgscene")
        assert sharp.data["scene"] == plain.data["scene"]
        assert plain.data["scene"]["m"]["components"]["Mover"] == {"Speed": 2.5, "Clip": "", "Name": "go"}
        sharp.undo.close()
    finally:
        schema.set_project_components({})


@built
def test_record_put_past_the_document_is_restored_by_undo(monkeypatch):
    """Открытый клип редактор кладёт в копию мимо правки. C# его не знал: правка падала, а потом Ctrl+Z удалял клип вместо
    прежнего. Теперь запись подкладывается без шага истории (seed), и отмена возвращает её."""
    monkeypatch.setattr(doc_link, "ENABLED", True)
    doc = Document()
    doc.data["clips"]["Walk.pganim"] = {"length": 1.0, "tracks": []}              # как открывают файл: мимо правки
    doc.patch("key", "clips", "Walk.pganim", ["length"], 2.0)
    assert doc.data["clips"]["Walk.pganim"]["length"] == 2.0 and doc.undo.count() == 1
    doc.undo.undo()
    assert doc.data["clips"]["Walk.pganim"] == {"length": 1.0, "tracks": []}
    doc.undo.close()
