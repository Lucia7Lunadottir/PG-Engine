"""Документ сцены: данные, выделение, отмена действий, сохранение.

Данные лежат в разделах (scene, ui, shader, vfx). Раздел — словарь {id: запись}.
Любая правка идёт через edit(): поэтому Ctrl+Z одинаково работает во всех окнах.
"""
from copy import deepcopy
import json
import uuid

from PyQt6.QtCore import QIODevice, QObject, QSaveFile, pyqtSignal
from PyQt6.QtGui import QUndoCommand, QUndoStack

from .sections import SECTIONS

FORMAT = 1


def replaced(record, keys, value):
    """Копия записи с одним изменённым значением. Всё нетронутое — общее со старой записью."""
    if not keys:
        return value
    return {**record, keys[0]: replaced(record.get(keys[0], {}), keys[1:], value)}


def new_id():
    return uuid.uuid4().hex[:12]


class _Edit(QUndoCommand):
    def __init__(self, doc, text, section, before, after, merge):
        super().__init__(text)
        self.doc, self.section, self.before, self.after = doc, section, before, after
        self.merge = merge

    def id(self):
        return 1 if self.merge else -1

    def mergeWith(self, other):
        if (self.merge, self.section, set(self.after)) != (other.merge, other.section, set(other.after)):
            return False
        self.after = other.after
        return True

    def redo(self):
        self.doc._write(self.section, self.after)

    def undo(self):
        self.doc._write(self.section, self.before)


class Document(QObject):
    changed = pyqtSignal(str, set)        # раздел, какие id изменились
    selected = pyqtSignal(str)            # раздел
    loaded = pyqtSignal()
    path_changed = pyqtSignal()

    def __init__(self):
        super().__init__()
        self.undo = QUndoStack(self)
        self.quiet, self.unsaid_changes, self.unsaid_selection = False, {}, set()
        self.path, self.language = None, ""     # language — на каком языке показывать игру; пусто — язык игрока
        self.data = {s: {} for s in SECTIONS}
        self.selection = {s: [] for s in SECTIONS}

    # --- правки -------------------------------------------------------
    def edit(self, text, section, changes, merge=None, force=False):
        """changes: {id: новая запись или None для удаления}. Записи после этого не меняют: ими
        пользуется и отмена. Нужно изменить — берут copy() или replaced().
        merge — одинаковая метка склеивает подряд идущие правки (перетаскивание) в одну отмену."""
        items = self.data[section]
        before, after = {i: items.get(i) for i in changes}, dict(changes)
        if before != after or force:            # порядок ключей Python при сравнении не замечает
            self.undo.push(_Edit(self, str(text), section, before, after, merge))

    def patch(self, text, section, item_id, keys, value, merge=None):
        """Изменить одно значение: keys — путь внутри записи."""
        self.edit(text, section, {item_id: replaced(self.data[section][item_id], keys, value)}, merge)

    def copy(self, section, item_id):
        return deepcopy(self.data[section][item_id])

    def _write(self, section, values):
        items = self.data[section]
        for item_id, value in values.items():
            if value is None:
                items.pop(item_id, None)
            else:
                items[item_id] = value
        self._tell_changed(section, set(values))
        kept = [i for i in self.selection[section] if i in items]
        if kept != self.selection[section]:
            self.select(section, kept)

    # --- много правок разом -------------------------------------------
    def hold(self):
        """Дальше пойдёт много правок: панели узнают о них разом, в release()."""
        self.quiet = True

    def release(self):
        self.quiet = False
        changes, self.unsaid_changes = self.unsaid_changes, {}
        chosen, self.unsaid_selection = self.unsaid_selection, set()
        for section, ids in changes.items():
            self.changed.emit(section, ids)
        for section in chosen:
            self.selected.emit(section)

    def _tell_changed(self, section, ids):
        if self.quiet:
            self.unsaid_changes.setdefault(section, set()).update(ids)
        else:
            self.changed.emit(section, ids)

    def _tell_selected(self, section):
        if self.quiet:
            self.unsaid_selection.add(section)
        else:
            self.selected.emit(section)

    def select(self, section, ids):
        ids = list(ids)
        if ids != self.selection[section]:
            self.selection[section] = ids
            self._tell_selected(section)

    def ordered(self, section):
        return sorted(self.data[section].items(), key=lambda pair: pair[1].get("order", 0))

    def next_order(self, section):
        return max((v.get("order", 0) for v in self.data[section].values()), default=0) + 1

    def delete(self, text, section, ids):
        gone = SECTIONS[section].with_dependents(self.data[section], ids)
        self.edit(text, section, {i: None for i in gone})

    def duplicate(self, text, section, ids):
        return self.insert_copies(text, section, self.data[section], ids)

    def insert_copies(self, text, section, items, ids):
        """Вставить копии записей items (своих или из буфера обмена) и выделить их."""
        copies, mapping = SECTIONS[section].clone(items, ids, new_id)
        order = self.next_order(section)
        for item in sorted(copies.values(), key=lambda v: v.get("order", 0)):
            item["order"] = order
            order += 1
        self.edit(text, section, copies)
        self.select(section, [mapping[i] for i in ids if i in mapping])
        return mapping

    # --- файл ---------------------------------------------------------
    def reset(self, data=None, path=None):
        self.undo.clear()
        self.data = {s: {} for s in SECTIONS} | (data or {})
        self.selection = {s: [] for s in SECTIONS}
        self.path = path
        self.loaded.emit()
        for s in SECTIONS:
            self.selected.emit(s)
        self.path_changed.emit()

    def load(self, path):
        """Сначала полностью проверяем файл и только потом заменяем открытую сцену."""
        with open(path, encoding="utf-8") as f:
            raw = json.load(f)
        self.reset(validate(raw), str(path))

    def save(self, path):
        write_file(path, {"format": FORMAT, **{name: SECTIONS[name].saved(items) for name, items in self.data.items() if SECTIONS[name].in_scene_file}})
        self.path = str(path)
        self.undo.setClean()
        self.path_changed.emit()


def write_file(path, raw):
    """Записать JSON рядом и подменить: сбой не портит старый файл."""
    out = QSaveFile(str(path))
    if not out.open(QIODevice.OpenModeFlag.WriteOnly):
        raise OSError(out.errorString())
    out.write(json.dumps(raw, ensure_ascii=False, indent=1).encode())
    if not out.commit():
        raise OSError(out.errorString())


def validate(raw):
    """Данные из файла -> проверенные данные документа. ValueError, если файл испорчен."""
    if not isinstance(raw, dict) or raw.get("format") != FORMAT:
        raise ValueError("unknown scene format")
    data = {}
    if isinstance(raw.get("ui"), dict) and isinstance(raw.get("scene"), dict):
        from .ui_presets import from_old        # не сверху: он сам знает про документ
        raw = {**raw, "scene": {**raw["scene"], **from_old(raw["ui"], len(raw["scene"]))}}
    for name, section in SECTIONS.items():
        items = deepcopy(raw.get(name, {}))
        if not isinstance(items, dict) or not all(isinstance(v, dict) for v in items.values()):
            raise ValueError(f"bad section: {name}")
        try:
            section.repair(items)
        except (KeyError, TypeError, AttributeError, ValueError) as error:
            raise ValueError(f"bad data in {name}: {error!r}") from error
        data[name] = items
    return data
