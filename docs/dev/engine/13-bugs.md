# 13. Как искать и чинить баги — на настоящих багах

Порядок всегда один: **повторить → измерить → сузить → найти строку → исправить причину → проверить**. Ниже четыре
настоящих бага этого движка: что было видно, какие команды и строки дали зацепку, код **до** и **после**. После них —
шпаргалка команд.

---

## Баг 1. Свет считает весь мир, хотя таблица давно готова (16.12)

### Что было видно

Профайлер в игре, внизу:

```
Свет: пересборок таблицы 0, порций точек 0, пересборка идёт: да
Видеокарта: живой свет Plasma   106 мс
```

### Зацепка

«Пересборка идёт: да» — значит, лучи видеокарты считают весь мир (`docs/dev/updates/6-land-light.md`). Но «пересборок 0» —
таблица ни разу не строилась заново. Значит, неправ **флаг**, а не свет. Ищем, где он ставится:

```bash
grep -n "Remaking" engine/src/PG.EditorHost/Scene/ClusterLight.cs
```

### Код до

```csharp
public bool Remaking { get => remakingNow; private set => remakingNow = value; }
private static volatile bool remakingNow;

private void Build(...)
{
    var token = (stop = new CancellationTokenSource()).Token;
    Remaking |= changed;                                  // (1) поставили флаг
    building = Task.Run(() =>
    {
        try { ... строим таблицу ... }
        catch (OperationCanceledException) { }
        finally
        {
            if (!token.IsCancellationRequested) Remaking = false;   // (2) сняли — только если НЕ отменили
        }
    }, token);
}

public void Stop()
{
    stop?.Cancel();                                       // (3) отменяет стройку
    ...
}
```

### Причина

Флаг ставится в (1), а снимается в (2) **только если стройку не отменили**. А отменяют её часто: `Stop()` (3) при
перезагрузке сцены и запуске Play, и каждая следующая стройка. Отменили — `finally` флаг не трогает — он `true`
навсегда.

Общий урок: **флаг «идёт работа» рядом с задачей рано или поздно расходится с ней.** Надёжнее спрашивать саму задачу.

### Код после

```csharp
public bool Remaking => remakeTask is { IsCompleted: false };     // «идёт» = задача есть и не закончилась
private Task? remakeTask;

private void Build(..., bool whole, bool changed)
{
    ...
    building = Task.Run(() => { ... }, token);
    if (whole && changed) remakeTask = building;   // эта стройка и есть «пересборка»
    else if (whole) remakeTask = null;             // прежнюю только что отменили
}

public void Stop()
{
    ...
    remakeTask = null;                              // остановили — пересборки нет
}
```

Отменённая задача — `IsCompleted == true`, поэтому флаг снимается сам, что бы ни случилось.

### Проверка

Play на её Main, профайлер: после первой таблицы «пересборка идёт: нет», Plasma больше не считает весь мир. Коммит `3c24940`.

**Но:** 17.12 на её снимке снова «пересборок 0, пересборка идёт: да» — значит, есть ещё путь, где задача долго не
заканчивается. Ищется тем же способом: счётчик перезапусков таблицы (`light.restarts` в `./pgctl profiler_recent`, добавлен 17.12; в окне профайлера пока не показан) покажет,
начинается ли стройка заново раз за разом.

---

## Баг 2. Отражения выключены, а процессор рисует 5 видов (17.12)

### Что было видно

Профайлер, процессор:

```
RenderSystem.Prepare        65 мс
RenderSystem.Extract        31 мс
views: Main×5 934, ShadowMap×4 458
```

`Main×5` — пять видов камеры, хотя камера одна.

### Сузить: какие это виды

Добавили в строку `views` число объектов в каждом виде и пометку «отр» для видов отражений
(`PG.Rendering/ProbeLight.cs`):

```csharp
+ " [" + string.Join(" ", RenderSystem.Views.Select(v =>
        (Mirrors.SidePass.AllViews.Contains(v) ? "отр" : "") + v.RenderObjects.Count)) + "]"
```

Вышло:

```
[отр201 отр201 отр201 отр201 130 84 98 115 161]
```

Четыре вида отражений по 201 объекту. И счётчик проходов отражений в том же отчёте: `плоскостей 0, снимок 0` —
**все выключены**.

### Опыты (не гадать — проверять)

| Попытка | Что сделали | Итог |
|---|---|---|
| 1 | выключенному проходу очищать список: `view.RenderObjects.Clear()` | снова 201 — кто-то собирает его заново каждый кадр |
| 2 | выключенному — пустая маска: `view.CullingMask = 0` | снова 201 — маску кто-то ставит обратно |
| вывод | значит, собирает сам рендерер прохода, хотя он `Enabled = false` | |

### Причина

У Stride `Enabled` проверяется только при **рисовании** (`Draw`). **Сбор видимого** (`Collect`) зовётся у всех
рендереров, и у выключенных тоже. Наш `SidePass.Small.CollectCore` этого не учитывал.

### Код до и после (`PG.Rendering/Mirrors/SidePass.cs`)

```csharp
protected override void CollectCore(RenderContext context)
{
    if (!Enabled) return;          // ← добавлена одна строка
    using (context.SaveViewportAndRestore())
    {
        ...
        owner.camera.Collect(context);
    }
}
```

### Проверка

```
было:  views: Main×5 934 [отр201 отр201 отр201 отр201 130 ...]
стало: views: Main×1 130 [130 84 98 115 161]
```

Записано в `dev/PITFALLS.md`, раздел «Stride». Коммит `a2c7bb8`.

---

## Баг 3. После правки вся сцена пустая (17.12)

### Что было видно

После правки тени земли — в кадре ничего, профайлер: `треугольников 19, вызовов 19, Main×5 0`. Ноль объектов **во всей
сцене**, хотя правили только землю.

### Зацепка: журнал движка

Ошибки движка идут в его журнал (stderr). В редакторе — «Консоль»; в замере без окна — `PG_SILENT=0`:

```bash
PG_SILENT=0 python3 editor/tools/play_bench.py . 15 5 2>&1 | grep "^LOG\|^ERR"
```

```
LOG message failed: Cannot add a component of type [Stride.Engine.ModelComponent] multiple times
```

### Причина

Код до:

```csharp
entity.Add(land.Model = new ModelComponent(ModelOf(land, ...)) { IsShadowCaster = false });
entity.Add(land.Shadow = new ModelComponent(ModelOf(land, ..., shadow: true)) { ... });   // ← второй на том же объекте
```

Stride не разрешает два `ModelComponent` на одном объекте и бросает исключение. Исключение случилось при загрузке
сцены (`reset`) — и остановило загрузку **всех** объектов после земли. Поэтому пустая вся сцена, а не одна земля.

### Код после (`PG.Rendering/Views/TerrainView.cs`)

```csharp
private static void ShowShadow(Entity entity, Land land)
{
    var model = ModelOf(land, land.ShadowDrawn, true);
    if (land.Shadow?.Entity is { } child && child.GetParent() == entity)
    {
        land.Shadow.Model = model;                 // уже есть — только поменять модель
        return;
    }
    land.Shadow = new ModelComponent(model) { IsShadowCaster = true, RenderGroup = Animation.ModelBatch.ShadowOnly };
    entity.AddChild(new Entity("Land shadow") { land.Shadow });      // вторая модель — на дочернем объекте
}
```

### Урок

Пустой кадр после правки — **сначала журнал**, а не код правки. Строка `message failed` называет исключение.

---

## Баг 4. «Вызовов стало 153 вместо 84» — какой коммит? (17.12)

### Что было видно

Тот же замер на движке от 14.12 и на нынешнем: `draws 84` против `draws 153`. Между ними 162 коммита.

### Сузить пополам по истории

Старую версию собираем **в отдельной папке**, чтобы не трогать рабочую:

```bash
git worktree add --detach /mnt/NewBaseD/pg-bench-old 60a3021      # копия на коммите 14.12
cd /mnt/NewBaseD/pg-bench-old/engine && sh build.sh
```

Скрипт одного шага: собрать, замерить, ответить git «хорошо» (выход 0) или «плохо» (выход 1); 125 — «не собралось,
пропусти»:

```sh
#!/bin/sh
cd /mnt/NewBaseD/pg-bench-old/engine || exit 125
sh build.sh > /tmp/build.log 2>&1 || exit 125
BENCH="/mnt/NewBaseD/FromSystem/Git Projects/PG Engine/editor/tools/play_bench.py"     # замер из рабочей папки: в старых коммитах его нет
draws=$(python3 "$BENCH" /mnt/NewBaseD/pg-bench-old 45 25 | grep "^DRAWS_MIN" | cut -d" " -f2)
[ -z "$draws" ] && exit 125
[ "$draws" -lt 120 ] && exit 0 || exit 1
```

```bash
cd /mnt/NewBaseD/pg-bench-old
git bisect start <плохой> <хороший>
git bisect run ./bisect_step.sh            # 162 коммита — 7 сборок
git bisect reset
```

### Ошибка, на которой учимся

Первый поиск нашёл **не тот** коммит. Признак брали из **одного последнего кадра**, а кадр с перерисовкой теней даёт 237
вызовов, без неё — 84. Повтор показал: один и тот же коммит дал 84, а потом 237. Исправили признак на **наименьшее за
прогон** (`DRAWS_MIN`) — второй поиск дал `50f61ad`.

### Причина

```bash
git show --stat 50f61ad
```

«Trees: one field for a model or a prefab». До этого коммита движок не умел брать дерево из **префаба**, а в её Main оба
вида деревьев — префабы. Движок 14.12 **лес не рисовал вовсе** — отсюда 84. Не регресс, а лес.

### Урок

Признак для деления должен быть **надёжным**: наименьшее или среднее за прогон, а не одно случайное число.

---

## Шпаргалка

| Что нужно | Команда или место |
|---|---|
| ошибки движка | «Консоль»; без окна — `PG_SILENT=0 python3 editor/tools/play_bench.py . 15 5 2>&1 \| grep "^LOG\|^ERR"` |
| первые кадры и загрузка по шагам | в журнале строки `first frame N: …` и `reset: …` |
| числа кадра в открытом редакторе | `./pgctl profiler_recent` |
| кто бросает тень, сколько видов | строка `views` в «Профайлере» |
| свет залип | «Свет: пересборок 0 … пересборка идёт: да» |
| где ставится значение | `grep -rn "Имя" engine/src` |
| когда появилось слово | `git log -S "слово" --oneline` |
| что менялось в файле | `git log --oneline -- путь` |
| какой коммит сломал | `git worktree add` + `git bisect run` (баг 4) |
| тест движка по одному классу | `dotnet test engine/tests/PG.Game.Tests --filter "FullyQualifiedName~Map"` |
| тест редактора по одному | `QT_QPA_PLATFORM=offscreen python -m pytest editor/tests/test_water.py -k foam` |
| движок, пока открыт редактор | не собирать: подождать, пока она закроет редактор (копий в `~/.cache` не делать, 19.12) |
| уровни подробности модели кривые | `PG.EditorHost --lod-shots модель.glb папка` — снимки каждого уровня (глава 6) |
| ловушки, которые уже были | `docs/dev/PITFALLS.md` |
| что когда обновляется | `docs/dev/updates/` |
