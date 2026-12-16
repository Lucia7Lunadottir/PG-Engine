# 11. Редактор и процессы

Редактор — это несколько программ: **редактор** (Python, PyQt6), **движок «Сцены»**, **процесс окон** (C#-окна),
**процесс игры** (Play). Они говорят **сообщениями** — строка JSON на сообщение; картинка кадра лежит в **общей памяти**.
Данные правит только редактор, через **документ с отменой**. Ниже — каждый механизм по коду. Код редактора на Python —
рядом пояснения, как это выглядело бы на C#.

## 1. Документ и отмена

`editor/pg_editor/core/document.py`. Данные — словари по разделам: `doc.data["scene"]` — `{id объекта: запись}`.

### Правка

```python
def edit(self, text, section, changes, merge=None, force=False):
    items = self.data[section]
    before = {i: items.get(i) for i in changes}          # (1)
    after = dict(changes)
    if before != after or force:                          # (2)
        self.undo.push(_Edit(self, str(text), section, before, after, merge))   # (3)
```

На C# это было бы:

```csharp
public void Edit(string text, string section, Dictionary<string, Record?> changes, string? merge = null)
{
    var items = Data[section];
    var before = changes.Keys.ToDictionary(id => id, id => items.GetValueOrDefault(id));
    if (!Same(before, changes)) undo.Push(new EditCommand(this, text, section, before, changes, merge));
}
```

1. Запомнить записи **до** правки (`None` = записи не было).
2. Ничего не поменялось — в историю не класть.
3. Положить в стек отмены. `QUndoStack.push` **сам сразу зовёт `redo()`** — правка применяется здесь.

### Команда отмены

```python
class _Edit(QUndoCommand):                      # QUndoCommand — готовый класс Qt, как ICommand с Do/Undo
    def redo(self):
        self.doc._write(self.section, self.after)     # сделать: записать «после»

    def undo(self):
        self.doc._write(self.section, self.before)    # отменить: вернуть «до»

    def id(self):
        return 1 if self.merge else -1                # Qt склеивает только правки с одинаковым id

    def mergeWith(self, other):                       # (1)
        mine = (self.merge, self.section, set(self.after))
        theirs = (other.merge, other.section, set(other.after))
        if mine != theirs:
            return False
        self.after = other.after                      # (2)
        return True
```

1. Перетаскивание мышью — сотня правок подряд. Qt спрашивает «склеить следующую с этой?». Склеиваются правки с **той
   же меткой**, того же раздела и тех же объектов.
2. Склеить = взять «после» новой; «до» остаётся от первой. Ctrl+Z вернёт объект туда, где он был до всего
   перетаскивания.

### Запись и оповещение

```python
def _write(self, section, values):
    items = self.data[section]
    for item_id, value in values.items():
        if value is None:
            items.pop(item_id, None)                  # None — удалить
        else:
            items[item_id] = value
    self._tell_changed(section, set(values))          # (1)
    kept = [i for i in self.selection[section] if i in items]
    if kept != self.selection[section]:
        self.select(section, kept)                    # (2)
```

1. Сигнал `changed(section, ids)` — как `event Action<string, HashSet<string>> Changed`. На него подписаны: связь с
   движком (`SceneSync`), C#-окна, «Сцена» (`docs/dev/updates/1-edit.md`, таблица).
2. Удалённое — снять с выделения.

**Правило: данные — только через `doc.edit` / `doc.patch`.** Записать в `doc.data` напрямую — мимо Ctrl+Z, и движок
об этом не узнает.

## 2. Сообщения: редактор ↔ движок

Движок — отдельный процесс; редактор пишет ему в stdin, читает stdout. `editor/pg_editor/engine/process.py`:

```python
def send(self, **message):
    if self.alive:
        self.process.write(json.dumps(message).encode() + b"\n")      # строка JSON + перевод строки
```

`send(type="frame", view="game", width=1920)` → движку уходит `{"type": "frame", "view": "game", "width": 1920}\n`.

На стороне движка (`PG.EditorHost/HostGame.cs`) — таблица «тип → что делать»:

```csharp
commands.On("reset", Reset);           // вся сцена
commands.On("change", Change);         // изменились объекты
commands.On("frame", m => BeginFrame(new ComponentReader(m)));   // нарисуй кадр
...
```

Все сообщения обеих сторон — `docs/PROTOCOL.md`.

## 3. Кадр: одна просьба в работе

```python
def request(self, channel="scene", **view):
    if not self.alive:
        return
    if self.waiting:                       # (1) движок ещё рисует прошлый
        self.wanted[channel] = view        #     запомнить только ПОСЛЕДНЮЮ просьбу этого окна
        return
    self.waiting = True
    self.asked = channel
    self.wanted.pop(channel, None)
    self.send(type="frame", view=channel, **view)

def _on_frame(self, message):              # (2) движок прислал «кадр готов»
    image = self.reader.read(message["width"], message["height"], message.get("offset", 0))   # (3)
    self.waiting = False
    served = self.asked
    if image is not None:
        {"game": self.game_frame, "editor": self.editor_frame}.get(served, self.frame).emit(image)   # (4)
    for channel in sorted(self.wanted, key=lambda c: c == served):     # (5)
        if self.alive and not self.waiting:
            self.request(channel, **self.wanted.pop(channel))
```

1. Пока движок занят, просьбы **не копятся**: у каждого окна («Сцена», «Игра») помнится одна, последняя. Иначе при
   медленном движке очередь росла бы, и картинка отставала бы всё больше.
2. Движок прислал `{"type": "frame", "width", "height", "offset"}`.
3. Сама картинка — не в сообщении, а в **общей памяти** (`engine/frames.py`): файл в `/run/user/…`, который видят оба
   процесса. 1920 × 1080 × 4 байта = 8 МБ — через JSON это было бы медленно.
4. Отдать окну, которое просило.
5. Следующая просьба — сначала окна, которое **не** рисовали в этот раз: «Сцена» и «Игра» идут по очереди.

## 4. C#-окно спрашивает данные у редактора

C#-окна живут в процессе окон и данные **не считают сами** — спрашивают редактор. Окно «Профайлер»
(`engine/src/PG.Editor/Profiling/ProfilerWindow.cs`):

```csharp
private void Load()
{
    JsonElement answer;
    try
    {
        answer = ExtensionHost.Current.Bridge.Call("profiler_reports");      // (1)
    }
    catch (EditorException)
    {
        return;                                                              // (2)
    }
    int now = answer.GetProperty("run").GetInt32();
    if (now != run)                                                          // (3)
    {
        run = now;
        Reset();
    }
    foreach (var report in answer.GetProperty("reports").EnumerateArray()) Show(ProfileReport.Read(report));
}
```

Отвечает команда пульта на Python (`editor/pg_editor/app/remote_profiler.py`):

```python
class ProfilerCommands:
    @command                                   # (4)
    def profiler_reports(self):
        """Profiler reports of the running game that arrived since the last call: {run, reports: [...]}."""
        return self.window.profiler.reports()  # (5)
```

1. `Bridge.Call("имя")` — синхронный вопрос редактору: окно **ждёт** ответ (JSON).
2. Редактор ответил ошибкой — не падать, показать прежнее.
3. `run` поменялся — игру запустили заново: начать график с чистого.
4. `@command` (декоратор Python — как атрибут `[Command]` в C#) — метод становится командой пульта. Ту же команду зовёт
   и `./pgctl profiler_reports`.
5. Отчёты, которые редактор накопил от игры.

**Правило: окну нужно новое — новая команда в `app/remote_*.py`, а не своя копия логики в C#.** Иначе две системы на
одно (`docs/ARCHITECTURE.md`, «Кто чем владеет»).

## 5. Движок просит правку: мазок кисти

Движок данные **не меняет** — он просит. Кисть земли (`docs/dev/updates/6-land-light.md`): движок считает мазок и
присылает `tool_change` с новыми строками полей; редактор кладёт их в документ `doc.edit(..., merge=метка мазка)` —
весь мазок одной отменой (склейка из раздела 1).

## 6. Пересборка движка без закрытия редактора

Процессы движка запускаются из **копии** сборки (`editor/pg_editor/engine/run_copy.py`): пересобрала движок — идущие
процессы доработают на старой копии, новые запустятся на новой. Редактор замечает новую сборку, когда его окно снова
активно (`app/engine_watch.py`), и перезапускает процессы движка; сцена и выделение остаются (`docs/dev/updates/5-files.md`).

## Как сделать своё

- **Новое сообщение редактор → движок**: `commands.On("имя", …)` в `HostGame`/`PlayGame`; отправка `send(type="имя", …)` в
  `editor/pg_editor/engine/`; строка в `docs/PROTOCOL.md`.
- **Новое C#-окно**: класс от `EditorWindow` (`docs/EDITOR_CSHARP.md`); данные — `Bridge.Call("твоя_команда")`; команда
  — метод с `@command` в `app/remote_*.py`.
- **Новая правка данных**: только `doc.edit`/`doc.patch` с понятным текстом (он виден в «Правка → Отменить …») и меткой
  `merge`, если правка идёт потоком (перетаскивание, ползунок).

## Проверить

- Ctrl+Z отменяет правку одним шагом; движок видит правку («Сцена» перерисовалась).
- `./pgctl имя_команды` даёт тот же ответ, что видит окно.
- Тесты окон — `engine/tests/PG.Editor.Tests`, редактора — `editor/tests` (без окна: `QT_QPA_PLATFORM=offscreen`).
