"""Документ на C# (её 16.12: «работать без Python»): правки, отмена, загрузка и сохранение — в процессе
PG.EditorHost --document (engine/src/PG.Editor/Core/DocService.cs), а здесь — копия данных для чтения.

Включается переменной PG_CSHARP_DOC=1 (пока проверяется; без неё — прежний документ на Python). Для остального редактора
ничего не меняется: doc.undo выглядит как QUndoStack (undo, redo, beginMacro, isClean…), doc.data — как раньше.
Просьба — строка JSON, ответ — строка JSON, по порядку; документ на C# никого не спрашивает, поэтому ожидание не зацикливается.
"""
import json
import os
import subprocess

from PyQt6.QtCore import QObject, pyqtSignal

ENABLED = os.environ.get("PG_CSHARP_DOC") == "1"


class Missing(Exception):
    """Документ на C# не знает этих записей (редактор положил их в копию мимо правки): прислать целиком."""

    def __init__(self, ids):
        super().__init__(ids)
        self.ids = ids


class DocError(ValueError):
    """Документ на C# отказал (испорченный файл — тоже): ValueError, как у прежней проверки файла."""


def _host():
    from ..engine.process import HOST
    from ..engine.run_copy import running
    return str(running(HOST))


def _generated():
    from pathlib import Path
    return str(Path(__file__).resolve().parents[1] / "data" / "generated")


LONG = 65536            # длиннее — строка уходит куском: где разошлись начало и конец (кисть меняет полосу земли)


CHUNK = 65536


def _common_start(a, b):
    """Сколько первых знаков совпадает: кусками по CHUNK (копируется только пройденное), в куске — делением пополам."""
    most, at = min(len(a), len(b)), 0
    while at < most and a[at:at + CHUNK] == b[at:at + CHUNK]:
        at += CHUNK
    low, high = at, min(at + CHUNK, most)
    while low < high:
        middle = (low + high + 1) // 2
        if a[at:middle] == b[at:middle]:
            low = middle
        else:
            high = middle - 1
    return min(low, most)


def _common_end(a, b, limit):
    """Сколько последних знаков совпадает (не больше limit) — так же кусками, с конца."""
    at = 0
    while at < limit and a[len(a) - min(at + CHUNK, limit):len(a) - at] == b[len(b) - min(at + CHUNK, limit):len(b) - at]:
        at = min(at + CHUNK, limit)
    low, high = at, min(at + CHUNK, limit)
    while low < high:
        middle = (low + high + 1) // 2
        if a[len(a) - middle:len(a) - at] == b[len(b) - middle:len(b) - at]:
            low = middle
        else:
            high = middle - 1
    return low


def delta(old, new, path, out):
    """Что поменялось в записи — шагами для C# (DocService.Apply): set (значение), del (ключ), cut (кусок строки).
    Нетронутое у правки общее со старой записью (replaced()) — проверка `is` мгновенная. Порядок ключей важен (файл
    байт в байт как у Python): разошёлся — поддерево уходит целиком."""
    if old is new:
        return
    if isinstance(old, dict) and isinstance(new, dict):
        kept = [k for k in old if k in new]
        if [k for k in new if k in old] != kept or any(k not in old for k in list(new)[:len(kept)]):
            out.append(["set", path, new])          # новый ключ не в конце или порядок другой
            return
        for k in old:
            if k not in new:
                out.append(["del", path + [k]])
        for k in new:
            if k in old:
                delta(old[k], new[k], path + [k], out)
            else:
                out.append(["set", path + [k], new[k]])
        return
    if isinstance(old, str) and isinstance(new, str) and len(new) > LONG:
        start = _common_start(old, new)
        end = _common_end(old, new, min(len(old), len(new)) - start)
        if start != len(old) or len(old) != len(new):
            out.append(["cut", path, start, len(old) - end, new[start:len(new) - end]])
        return
    if old != new or type(old) is not type(new):
        out.append(["set", path, new])


class UndoLink(QObject):
    """История Ctrl+Z, которая живёт в C#: те же имена, что у QUndoStack, которыми пользуется редактор."""
    cleanChanged = pyqtSignal(bool)
    canUndoChanged = pyqtSignal(bool)
    canRedoChanged = pyqtSignal(bool)

    def __init__(self, doc):
        super().__init__(doc)
        self.doc = doc
        log = os.environ.get("PG_DOC_LOG")             # куда писать ошибки процесса документа (для разбора); иначе — никуда
        self.process = subprocess.Popen(["dotnet", _host(), "--document", _generated()], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                        stderr=open(log, "a") if log else subprocess.DEVNULL, text=True, encoding="utf-8", bufsize=1)
        self._clean, self._count, self._can_undo, self._can_redo = True, 0, False, False

    def call(self, **message):
        """Просьба документу на C#; записи, которые он сделал (отмена, повтор), ложатся в копию по порядку."""
        self.process.stdin.write(json.dumps(message, ensure_ascii=False, default=str) + "\n")
        self.process.stdin.flush()
        line = self.process.stdout.readline()
        if not line:
            raise DocError("C# document process is gone")
        reply = json.loads(line)
        if not reply["ok"]:
            if "missing" in reply:
                raise Missing(reply["missing"])
            raise DocError(reply["error"])
        for section, values in reply["writes"]:
            self.doc._write(section, values)
        self._state(reply)
        return reply

    def _state(self, reply):
        for name, signal in (("clean", self.cleanChanged), ("can_undo", self.canUndoChanged), ("can_redo", self.canRedoChanged)):
            if reply[name] != getattr(self, f"_{name}"):
                setattr(self, f"_{name}", reply[name])
                signal.emit(reply[name])
        self._count = reply["count"]

    # --- как у QUndoStack ---------------------------------------------------------------------------
    def undo(self):
        self.call(do="undo")

    def redo(self):
        self.call(do="redo")

    def beginMacro(self, text):
        self.call(do="begin_macro", text=str(text))

    def endMacro(self):
        self.call(do="end_macro")

    def setClean(self):
        self.call(do="set_clean")

    def clear(self):
        self.call(do="clear")

    def isClean(self):
        return self._clean

    def canUndo(self):
        return self._can_undo

    def canRedo(self):
        return self._can_redo

    def count(self):
        return self._count

    def close(self):
        if self.process.poll() is None:
            self.process.stdin.close()
            try:
                self.process.wait(2)
            except subprocess.TimeoutExpired:
                self.process.kill()
