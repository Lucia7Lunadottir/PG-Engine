# 12. Сборка игры

Сборка превращает проект (исходники) в **папку, которая запускается**: движок, код игры, данные в пакете, готовые
шейдеры. У нас её ведёт `editor/pg_editor/engine/game_build.py` — цепочка шагов, каждый зовёт следующий, когда готов.
Ниже — по коду. Код на Python; рядом пояснения.

## 1. Цепочка шагов

```
build → _pack_engine (движок под каждый графический API) → _bundle → _copy (файлы в пакет, в фоне)
      → _files_done → проверка без окна → _checked → _finish (встать на место прошлой сборки)
```

Каждый шаг запускает программу (`dotnet`, сам движок) **не дожидаясь** её: когда она закончится, Qt позовёт следующий
шаг (`self._run(программа, аргументы, следующий_шаг)`). Поэтому окно редактора не висит во время сборки.

### Начало

```python
def build(self, project, values, start):
    if self.busy:
        return                                                    # (1)
    ...
    self.place = settings.place(values)                           # (2)
    self.draft = self.place.with_name(f".{self.place.name}.building")   # (3)
    if not settings.is_ours(self.place):
        return self._end(error="build.foreign")                   # (4)
    self.apis = settings.graphics_order(self.values)              # (5)
    self.waiting = list(self.apis)
    self._pack_engine()
```

1. Одна сборка за раз.
2. Куда: `Build/<имя игры> <система>` в проекте.
3. Собирается **рядом**, в скрытой папке: прошлая сборка цела, пока новая не готова целиком.
4. Чужую папку (не нашей сборки) не трогаем никогда.
5. Под какие графические API: «Автоматически» для Windows — Direct3D 11 → Direct3D 12 → Vulkan.

### Движок

```python
def _pack_engine(self):
    if not self.waiting:
        return self._bundle()                                     # все API готовы
    self.api = self.waiting.pop(0)
    self.print = fingerprint(self.engine)                         # (1)
    folder = self.cache / self.flavour_of(self.api)
    mark = self.cache / f"{self.flavour_of(self.api)}.print"
    if mark.exists() and mark.read_text() == self.print and folder.is_dir():
        return self._pack_engine()                                # (2)
    publish = ["publish", str(self.engine / "src/PG.EditorHost"), "-c", "Release",
               "-r", self.values["target"], "--self-contained", "true",             # (3)
               "-o", str(folder), "-p:DebugType=none",
               f"-p:StrideGraphicsApi={self.api}", ...]                              # (4)
    ...
    if self.values["target"] == settings.WINDOWS and self.api == self.apis[0] and sys.platform != "win32":
        return self._run("sh", [str(self.engine / "build-native-windows.sh")], ...)  # (5)
    self._run("dotnet", publish, self._engine_done)
```

1. **Отпечаток** исходников движка.
2. Движок не менялся с прошлой сборки — взять готовый: сборка игры занимает секунды, а не минуты.
3. `-r linux-x64` / `win-x64` — под какую систему; `--self-contained` — .NET едет вместе с игрой, игроку ничего ставить
   не нужно.
4. Движок собирается отдельно под каждый графический API (у Stride это разные сборки).
5. Под Windows с Linux: сначала свои библиотеки на C (Box3D, miniaudio, meshoptimizer) через mingw.

### Файлы — в фоне

```python
def _copy(self):
    shutil.rmtree(self.draft, ignore_errors=True)
    code = scripts.game_dll(self.project) if scripts.has_scripts(self.project) else None     # (1)
    threading.Thread(target=self._copy_aside, args=(code,), daemon=True).start()            # (2)

def _copy_aside(self, code):
    ...
    exe = game_files.Packer(self.player, HOST, self.project, self.values, self.start, code, self.draft, tell).run()   # (3)
    game_files.licenses(self.engine / "licenses.json", self.draft)                          # (4)
    self._copied.emit(str(exe), "")                                                          # (5)
```

1. Код игры — уже собранный `Game.dll`.
2. Отдельный поток: упаковка сотен мегабайт не должна вешать окно.
3. `Packer` (`game_files.py`): сцены, модели, картинки, звуки, переводы, код — в пакет `Data/Game.pgpack`. Не едут
   исходники (`.cs`, `Scripts`, `Editor`, `.blend`, `.psd`, `.kra`).
4. Лицензии библиотек — рядом с игрой (их условие).
5. Сигнал Qt из потока — так безопасно вернуться в главный поток (как `Dispatcher.Invoke` в C#).

### Проверка без окна

```python
def _files_done(self, exe, error):
    ...
    if self.values["target"] != settings.LINUX:
        return self._finish()                          # (1) чужую программу здесь не запустить
    ...
    self._run(str(self.exe), ["--player", str(self.draft / "Data"), "--check"], self._checked, {...})   # (2)

def _checked(self, code):
    """Игру прошли по всем сценам без окна. Упала — такую сборку не отдаём."""
    if code != 0:
        return self._end(error="\n".join(self.said[-12:]) or "build.check_failed")         # (3)
    self._finish()
```

1. Windows-сборку на Linux так не запустить (её проверка — под Wine, `engine/wine-check.sh`).
2. Собранная игра запускается с `--check`: проходит все сцены без окна. **Заодно собираются шейдеры**, нужные именно этой
   игре, — игрок их ждать не будет.
3. Упала — последние 12 строк её журнала — в окно «Сборка», а прошлая сборка остаётся на месте.

### Встать на место

```python
def replace(ready, place):
    """Готовая сборка встаёт на место прошлой. Чужую папку не трогаем."""
    if not settings.is_ours(place):
        raise OSError(str(place))
    old = place.with_name(f".{place.name}.previous")
    if old.exists():
        shutil.rmtree(old)
    if place.exists():
        place.rename(old)                    # (1)
    Path(ready).rename(place)                # (2)
    shutil.rmtree(old, ignore_errors=True)   # (3)
```

1. Прошлую — в сторону (переименование мгновенно).
2. Новую — на её место.
3. Прошлую удалить. Сбой посреди — на диске всегда целая сборка, старая или новая.

## 2. Игра читает файлы только через `GameFiles`

`engine/src/PG.Core/GameFiles.cs`:

```csharp
public static bool Exists(string path) => Packed(path) is { } name ? pack!.Has(name) : File.Exists(path);
public static byte[] ReadAllBytes(string path) => Packed(path) is { } name ? pack!.Read(name) : File.ReadAllBytes(path);
public static Stream OpenRead(string path) => Packed(path) is null ? File.OpenRead(path) : new MemoryStream(ReadAllBytes(path));
public static DateTime Time(string path) => Packed(path) is null ? File.GetLastWriteTimeUtc(path) : default;
```

`Packed(path)` — лежит ли этот путь в пакете. В редакторе пакета нет — читается диск; в собранной игре — пакет. Код
движка **одинаковый**. Прочитаешь файл мимо `GameFiles` (`File.ReadAllBytes` напрямую) — в редакторе работает, а в
собранной игре файла не окажется.

## 3. Защита пакета

Пакет шифруется (ChaCha20), ключ свой у каждой сборки. Ключ не лежит рядом — он **вписывается в библиотеку на C**
(`game_files.py`):

```python
def lock(library, key):
    """Вписать ключ игры в готовую библиотеку: в файлах игры его нет."""
    data = bytearray(Path(library).read_bytes())
    at = data.find(LOCK)                                  # (1)
    if at < 0:
        raise OSError("no place for the key")
    data[at + KEY:at + 2 * KEY] = bytes(k ^ LOCK[i] ^ (i * 73 + 19) % 256 for i, k in enumerate(key))   # (2)
    Path(library).write_bytes(data)
```

1. В библиотеке заранее оставлено место — метка `LOCK`.
2. Ключ записывается туда, перемешанный с меткой (XOR): в байтах библиотеки его не видно как есть. Читает ключ
   `PG.Physics/GameLock.cs`.

Честный предел: игра обязана открыть свои файлы сама — ключ в ней есть. Это защита от распаковщиков и любопытных, не от
опытного взломщика (у Unity и Unreal так же).

## Как сделать своё

- **Новый тип файла в сборке** — правило в `game_files.py` (`Packer`: едет или нет) и чтение в игре только через
  `GameFiles`.
- **Новая система** (Android, консоль) — `-r <система>` в `publish`, натив под неё (образец —
  `build-native-windows.sh`), профиль в окне «Сборка».
- **Новый шаг сборки** — метод `_шаг` в `GameBuild` между двумя другими: предыдущий зовёт его вместо следующего.

## Проверить

- «Собрать и запустить». Что пошло не так у игрока — `~/.local/share/PG Games/<название>/Player.log`.
- Второй раз без правок движка — шаг «движок» пропускается (отпечаток совпал).
