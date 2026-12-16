"""Документ сцены: данные, выделение, отмена действий, сохранение.

Данные лежат в разделах (scene, materials, shader, vfx, logic…; список — core/sections.py).
Раздел — словарь {id: запись}, запись — словарь (как JSON-объект).

Любая правка идёт через edit() или patch(): поэтому Ctrl+Z одинаково работает во всех окнах.
В Unity это Undo.RecordObject + SetDirty: без них правка есть, а отмены нет.

Окна не спрашивают документ «что нового» — они подписаны на его сигналы:
changed(раздел, ids) после правки, selected(раздел) после смены выделения.
"""
from copy import deepcopy
import json
import uuid

from PyQt6.QtCore import QIODevice, QObject, QSaveFile, pyqtSignal
from PyQt6.QtGui import QUndoCommand, QUndoStack

from . import doc_link
from .sections import SECTIONS

FORMAT = 1


def replaced(record, keys, value):
    """Копия записи с одним изменённым значением. Всё нетронутое — общее со старой записью."""
    if not keys:
        return value
    return {**record, keys[0]: replaced(record.get(keys[0], {}), keys[1:], value)}


def new_id():
    """Новый id записи: 12 случайных букв и цифр (как GUID в Unity, только короче)."""
    return uuid.uuid4().hex[:12]


class _Edit(QUndoCommand):
    """
    Одна правка в истории Ctrl+Z. QUndoCommand — готовый класс Qt: стек отмены (QUndoStack) сам зовёт
    redo() при добавлении и при Ctrl+Y, undo() при Ctrl+Z. Правка помнит записи «до» и «после» целиком.
    """

    def __init__(self, doc, text, section, before, after, merge):
        super().__init__(text)
        self.doc = doc
        self.section = section
        self.before = before            # {id: запись до правки, None — записи не было}
        self.after = after              # {id: запись после, None — запись удалили}
        self.merge = merge              # метка склейки или None

    def id(self):
        """Qt пробует склеить правки только с одинаковым id(); -1 — «не склеивать никогда»."""
        return 1 if self.merge else -1

    def mergeWith(self, other):
        """Склеить следующую правку с этой (тащат мышью — сотня правок станет одной отменой).
        Склеиваются только правки с той же меткой, того же раздела и тех же записей."""
        mine = (self.merge, self.section, set(self.after))
        theirs = (other.merge, other.section, set(other.after))
        if mine != theirs:
            return False
        self.after = other.after
        return True

    def redo(self):
        """Сделать (и повторить после отмены): записать «после»."""
        self.doc._write(self.section, self.after)

    def undo(self):
        """Отменить: вернуть «до»."""
        self.doc._write(self.section, self.before)


class Document(QObject):
    """
    Всё, что открыто в редакторе: данные по разделам, выделение, история отмены, путь файла сцены.
    Один на весь редактор; панели получают его в конструкторе и подписываются на сигналы.
    QObject — потому что у Qt сигналы бывают только у наследников QObject.
    """
    changed = pyqtSignal(str, set)        # раздел, какие id изменились
    selected = pyqtSignal(str)            # раздел: в нём поменялось выделение
    loaded = pyqtSignal()                 # открыли другую сцену или новую: перечитать всё
    path_changed = pyqtSignal()           # сохранили под другим именем или открыли файл: заголовок окна

    def __init__(self):
        super().__init__()
        # история Ctrl+Z: на C# (PG_CSHARP_DOC=1, core/doc_link.py) или готовый класс Qt
        self.link = doc_link.UndoLink(self) if doc_link.ENABLED else None
        self.undo = self.link or QUndoStack(self)
        self.quiet = False                            # True между hold() и release()
        self.unsaid_changes = {}                      # {раздел: ids} — правки, о которых ещё не сказали
        self.unsaid_selection = set()                 # разделы, где выделение поменялось молча
        self.path = None                              # файл сцены; None — ещё не сохраняли
        self.language = ""                            # на каком языке показывать игру; пусто — язык игрока
        self.data = {s: {} for s in SECTIONS}         # {раздел: {id: запись}}
        self.selection = {s: [] for s in SECTIONS}    # {раздел: [id выделенных]}

    # --- правки -------------------------------------------------------
    def edit(self, text, section, changes, merge=None, force=False):
        """changes: {id: новая запись или None для удаления}. Записи после этого не меняют: ими
        пользуется и отмена. Нужно изменить — берут copy() или replaced().
        merge — одинаковая метка склеивает подряд идущие правки (перетаскивание) в одну отмену."""
        items = self.data[section]
        before = {i: items.get(i) for i in changes}
        after = dict(changes)
        if self.link:                           # документ на C#: помнит он; ему — только что поменялось (doc_link.delta)
            whole, deltas = {}, {}
            for i, record in after.items():
                if before[i] is None or record is None:
                    if before[i] is not record:
                        whole[i] = record
                else:
                    steps = []
                    doc_link.delta(before[i], record, [], steps)
                    if steps:
                        deltas[i] = steps
            if whole or deltas or force:
                try:
                    self.link.call(do="edit", text=str(text), section=section, changes=whole, deltas=deltas, merge=merge, force=True)
                except doc_link.Missing as missing:     # запись лежала в копии мимо правки: в C# её нет —
                    # подложить прежнюю без шага истории (Ctrl+Z вернёт её, а не удалит) и повторить правку
                    self.link.call(do="seed", section=section, records={i: before[i] for i in missing.ids})
                    self.link.call(do="edit", text=str(text), section=section, changes=whole, deltas=deltas, merge=merge, force=True)
                self._write(section, after)
        elif before != after or force:          # порядок ключей Python при сравнении не замечает
            self.undo.push(_Edit(self, str(text), section, before, after, merge))

    def patch(self, text, section, item_id, keys, value, merge=None):
        """Изменить одно значение: keys — путь внутри записи."""
        self.edit(text, section, {item_id: replaced(self.data[section][item_id], keys, value)}, merge)

    def copy(self, section, item_id):
        """Глубокая копия записи: её можно менять как угодно и потом отдать в edit()."""
        return deepcopy(self.data[section][item_id])

    def _write(self, section, values):
        """Положить записи в раздел (None — удалить), сказать панелям, снять выделение с удалённых.
        Зовут только redo()/undo() правки — напрямую нельзя, иначе мимо Ctrl+Z."""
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
        """Конец пачки правок после hold(): разослать накопленные changed и selected по одному разу."""
        self.quiet = False
        changes = self.unsaid_changes
        self.unsaid_changes = {}
        chosen = self.unsaid_selection
        self.unsaid_selection = set()
        for section, ids in changes.items():
            self.changed.emit(section, ids)
        for section in chosen:
            self.selected.emit(section)

    def _tell_changed(self, section, ids):
        """Сказать панелям о правке сразу или, между hold() и release(), запомнить на потом."""
        if self.quiet:
            self.unsaid_changes.setdefault(section, set()).update(ids)
        else:
            self.changed.emit(section, ids)

    def _tell_selected(self, section):
        """То же для выделения."""
        if self.quiet:
            self.unsaid_selection.add(section)
        else:
            self.selected.emit(section)

    def select(self, section, ids):
        """Выделить записи раздела (как Selection.objects). Выделение не попадает в Ctrl+Z."""
        ids = list(ids)
        if ids != self.selection[section]:
            self.selection[section] = ids
            self._tell_selected(section)

    def ordered(self, section):
        """Записи раздела [(id, запись)] по полю order — порядок в «Иерархии»."""
        return sorted(self.data[section].items(), key=lambda pair: pair[1].get("order", 0))

    def next_order(self, section):
        """order для новой записи: в самый конец списка."""
        return max((v.get("order", 0) for v in self.data[section].values()), default=0) + 1

    def delete(self, text, section, ids):
        """Удалить записи вместе с зависимыми (у объекта сцены — с детьми). Одна отмена на всё."""
        gone = SECTIONS[section].with_dependents(self.data[section], ids)
        self.edit(text, section, {i: None for i in gone})

    def duplicate(self, text, section, ids):
        """Ctrl+D: копии записей рядом с исходными, выделены копии. Возвращает {старый id: новый id}."""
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
        """Заменить всё открытое: новая сцена (data=None) или загруженная. История отмены очищается."""
        if self.link:
            self.link.call(do="reset", data=data or {}, path=str(path) if path else None)
        else:
            self.undo.clear()
        self._replace(data, path)

    def _replace(self, data, path):
        """Положить новые данные в копию и сказать всем окнам (без истории: её уже очистили)."""
        self.data = {s: {} for s in SECTIONS} | (data or {})
        self.selection = {s: [] for s in SECTIONS}
        self.path = path
        self.loaded.emit()
        for s in SECTIONS:
            self.selected.emit(s)
        self.path_changed.emit()

    def load(self, path):
        """Сначала полностью проверяем файл и только потом заменяем открытую сцену."""
        if self.link:                           # проверяет и чинит файл C# (SchemaRules) — так же, как validate
            from . import schema                # компоненты из кода её проекта: C# заполнит их поля так же
            self._replace(self.link.call(do="load", path=str(path), project=schema.PROJECT_RAW)["data"], str(path))
            return
        with open(path, encoding="utf-8") as f:
            raw = json.load(f)
        self.reset(validate(raw), str(path))

    def save(self, path):
        """Записать сцену в файл .pgscene. Разделы, которые живут в своих файлах (материалы…), сюда не идут."""
        if self.link:
            self.link.call(do="save", path=str(path))
            self.path = str(path)
            self.path_changed.emit()
            return
        raw = {"format": FORMAT}
        for name, items in self.data.items():
            section = SECTIONS[name]
            if section.in_scene_file:
                raw[name] = section.saved(items)
        write_file(path, raw)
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
        from .ui_presets import from_old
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
