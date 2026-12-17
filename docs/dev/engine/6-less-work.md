# 6. Меньше работы — та же картинка

Быстрый движок рисует не быстрее, а **меньше**: не рисует то, чего не видно; рисует проще то, что далеко; не
пересчитывает то, что не поменялось; считает заранее то, что не меняется. Ниже — каждый приём на нашем коде.

**Главное правило:** сначала померить, где упор (процессор или видеокарта, какой проход), потом убирать работу там.

## 1. Уровни подробности: по доле экрана, с запасом

`PG.Rendering/LodSwitch.cs` — для отдельных моделей:

```csharp
private const float FirstSwitch = .35f;     // (1) доля высоты экрана, ниже которой пора упрощать
private const float NextSwitch = .45f;      //     каждый следующий уровень — во столько раз мельче
private const float Calm = 1.15f;           // (2) обратно — чуть позже: на границе модель не мигает

public void Update(Vector3 eye, float fieldOfView)
{
    float lens = MathF.Tan(MathUtil.DegreesToRadians(fieldOfView) / 2);
    for (int i = entries.Count - 1; i >= 0; i--)
    {
        var entry = entries[i];
        if (entry.Component.Entity is not { } entity)
        {
            entries.RemoveAt(i);                    // (3) объект убрали — забыть
            continue;
        }
        var world = entity.Transform.WorldMatrix;
        float size = entry.Radius * world.ScaleVector.Length() / MathF.Sqrt(3);         // (4)
        float part = size / Math.Max(.01f, (world.TranslationVector - eye).Length() * lens);   // (5)
        int level = entry.Screens.Length > 0 ? LodScreens.Level(...) : Wanted(part, entry);
        if (level == entry.Level) continue;         // (6)
        entry.Level = level;
        entry.Component.Model = level < 0 ? Nothing : entry.Levels[level];             // (7)
    }
}

private static int Wanted(float part, Entry entry)
{
    float edge = FirstSwitch;
    for (int level = 0; level < entry.Levels.Length - 1; level++, edge *= NextSwitch)
        if (part > edge * (level < entry.Level ? Calm : 1f)) return level;             // (8)
    return entry.Levels.Length - 1;
}
```

1. Пороги: полная модель, пока она больше 35 % высоты экрана; дальше 35 % × 0,45, × 0,45²…
2. **Запас (гистерезис)**: вернуться к подробному уровню можно, только когда модель больше порога **на 15 %**. Без него
   камера у границы переключала бы модель каждый кадр — мигание и лишняя подготовка Stride.
3. Обход с конца — чтобы `RemoveAt` не сдвигал непройденное.
4. Радиус с масштабом объекта (`ScaleVector.Length() / √3` — средний масштаб по трём осям).
5. **Доля экрана** = радиус / (расстояние × тангенс половины угла обзора). Не метры: на 4K и на Steam Deck одинаково.
6. Не поменялось — не трогать: **новая модель у `ModelComponent` — Stride заново готовит все её детали**.
7. `level < 0` — меньше последнего порога: не рисовать вовсе.
8. Запас работает только в сторону «подробнее» (`level < entry.Level`).

Для пачек (лес, рассыпка) — бюджет треугольников, `PG.Rendering/Animation/ModelBatches.cs`:

```csharp
internal static float Detail => .045f * Quality.Now.Detail;     // треугольников на пиксель квадрата вокруг модели при экране 1080

private int LevelFor(float part, int now)
{
    ...
    float wanted = Detail * (part * 1080) * (part * 1080);                    // (1)
    int level = levels.Length - 1;
    while (level > 0 && file.Triangles[level] < wanted * (level < now ? 1 / Calm : 1)) level--;   // (2)
    return level;
}
```

1. Модель занимает квадрат `part × 1080` точек; ей нужно 0,045 треугольника на точку этого квадрата (× настройка
   качества).
2. Самый простой уровень, у которого треугольников **не меньше нужного**, с тем же запасом.

То же самое для тысяч копий считает видеокарта (`PgCulling`, глава 3, раздел 4):

```hlsl
float wanted = Mode.z * part * part;                       // Mode.z = Detail * 1080²
while (level > 0 && Triangles(level) < wanted) level = level - 1;
level = min(level + (int)(Mode.x + 0.5f), last);           // в тени — на ShadowSkip (2) уровня проще
```

### Настройки LOD модели (с 17.12)

В «Свойствах» модели (её `.meta`, часть `import`) — **список уровней**, как LOD Group в Unity:

| Поле | Что значит |
|---|---|
| `Lods` — строки (до 4) | уровень рисуется, пока модель занимает на экране не меньше `Screen` % высоты; `Triangles` — % треугольников от полной (у первого всегда 100); `Parts` — галочками, какие детали модели на этом уровне (как Renderers у LOD Group); ничего не отмечено — по именам: «…_LODk» только на уровне k, без _LOD — на всех |
| `Impostor` | ниже последней строки — импостор; выключено — последний уровень |
| `Cull` | ниже этой доли экрана, % — не рисуется; 0 — рисуется всегда |

Под полями — **полоса уровней** (`PG.Editor/Inspector/LodBar.cs`): куски LOD 0, LOD 1…, импостор, «не рисуется» по порогам, а
под ней снимок, треугольники и порог каждого уровня. Считает их движок тем же упрощением, что при загрузке
(`editor/pg_editor/engine/lod_preview.py` → `PG.EditorHost --lod-shots`), в фоне.

Как это доходит до движка: `ModelSettings.Plan` → `LodScreens` (`Planned`, `Triangles`, `Impostor`, `Cull`) →
`MeshSimplifier.Shares` строит ровно столько уровней, сколько строк; выбор уровня — `LodScreens.Level` (отдельные модели),
`ModelBatches.LevelFor` (пачки), шейдер `PgCulling` (осевшие копии: порог «не рисовать» — `Veil.z`, импостор —
`ResidentSet.ImpostorPart`). Старые настройки (`LodLevels`, `LodQuality`, `LodMode`, `Lod0…Lod3`) переводятся в список при
чтении (`model_import.lods_from_old`) и при переносе из Unity (`UnityLods.cs`).

Свои уровни в модели (`AuthoredLods.cs`) — как у Unity: уровень k — все детали «…_LODk», имена до _LOD любые (её осина:
`AspenTrunk2_LOD1`, `Billboard_LOD3`). До 17.12 детали группировались по имени без _LOD, и деталь с одним уровнем
(«Billboard_LOD3») рисовалась на всех уровнях — billboard стоял внутри настоящего дерева. Префабы Unity часто дают уровню
детали другого уровня (листва LOD0 на LOD1 и LOD2 у её осины) — это и есть `Parts`. Перенос `Parts` из префаба Unity пока
не сделан: галочки ставятся в «Свойствах».

### Посмотреть уровни глазами

```bash
engine/src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost --lod-shots путь/модель.glb /папка/снимков [настройки.json]
```

Снимает каждый уровень и пишет строку `LODS {…}`: треугольники, снимки, пороги (в stderr — stdout у движка занят разговором с редактором). Уровни строит тот же
`MeshSimplifier.Levels`, что и движок. Так нашли 17.12 «кривые LOD» сосны: грубые уровни для толпы (`CrowdParts`) строились
без предела искажения — 16 треугольников, косые плоскости на палке. Теперь у них предел `RoughError` (3 % размера модели):
не выходит — уровня нет, дальше сменит импостор.

## 2. Импостор: совсем далеко — картинка

Меньше 10 % высоты кадра (`Impostors.Part`) — квадрат со снимками модели со всех сторон. Шейдер точек
(`PG.Rendering/Impostors/ImpostorShader.cs`) берёт **три ближайших снимка и смешивает**:

```hlsl
float3 d = normalize(InstanceData.xyz + float3(0, 0.00001, 0));     // (1) откуда смотрим, в осях модели
float2 o = d.xz / (abs(d.x) + abs(d.y) + abs(d.z));                 // (2) направление → точка на октаэдре
if (d.y < 0)
    o = (1 - abs(o.yx)) * float2(o.x >= 0 ? 1 : -1, o.y >= 0 ? 1 : -1);   //     нижняя половина — развернуть
float last = Frames - 1;
float2 g = (o * 0.5 + 0.5) * last;                                  // (3) клетка атласа (12 × 12 снимков)
float2 cell = min(floor(g), last - 1);
float2 t = g - cell;
float2 f0 = cell;                                                   // (4) три ближайших снимка — треугольник клеток
float2 f1 = cell + float2(1, 0);
float2 f2 = cell + float2(0, 1);
float3 w = float3(1 - t.x - t.y, t.x, t.y);                         //     их веса
if (t.x + t.y > 1) { ... другой треугольник клетки ... }
float4 c = Colors.Sample((f0 + inside) / Frames) * w.x
         + Colors.Sample((f1 + inside) / Frames) * w.y
         + Colors.Sample((f2 + inside) / Frames) * w.z;             // (5)
Color = c.rgb;
Alpha = c.a;
```

1. Направление взгляда на модель (его положил шейдер вершин, глава 3).
2. **Октаэдр**: все направления сферы раскладываются в квадрат без дыр — так 144 снимка лежат в одной картинке.
3. Где мы на сетке снимков.
4. Квадрат клетки делится на два треугольника; берём три угла своего треугольника и веса по расстоянию до них.
5. Смесь трёх снимков — при повороте камеры картинка перетекает, а не прыгает.

Переход модель ↔ квадрат — полоса 40 % порога (`Impostors.Blend`): обе рисуются, каждая своими точками экрана.

## 3. Тень проще, чем вид

| Кто | Как | Где |
|---|---|---|
| пачки | на 2 уровня проще (`ShadowSkip`); мельче 5 % экрана (`ShadowFrom`) — тени нет | `ModelBatches.cs`, `PgCulling` |
| земля | своя сетка на тех же буферах, ошибка до 6 точек вместо 1,5 | `TerrainChunk.Shadow`, `ChooseShadow` |
| дальше тумана | теней нет | `CalmShadows.Distance` |

Земля, `PG.Rendering/Views/TerrainChunk.cs`:

```csharp
public const float ShadowError = 6f;        // тени хватает формы с такой ошибкой, точек экрана; глазу — 1,5

public void ChooseShadow(Vector3 eye, float pixels)
{
    if (Shadow is null) return;
    float scale = Scale(eye, pixels);
    int level = Levels - 1;
    while (level > 0 && errors[level] * scale > ShadowError) level--;      // самый простой с ошибкой ≤ 6 точек
    (Shadow.Draw.StartLocation, Shadow.Draw.DrawCount) = Ranges[level];     // свой диапазон, те же буферы
}
```

На её Main: земля в тени 677 тыс. → 205 тыс. треугольников (17.12).

## 4. Не перерисовывать то, что не поменялось

Тени — `PG.Rendering/Shadows/CalmShadows.cs`:

```csharp
fresh = main is null
     || clock.Elapsed.TotalMilliseconds >= Every                                       // (1)
     || !datas.TryGetValue(main, out var now)
     || now.VisibleLightsWithShadows.Exists(l => !kept.ContainsKey(l))                // (2)
     || kept.Count == 0;
if (fresh)
{
    clock.Restart();
    CollectFull(context, datas);                                                       // (3)
    kept.Clear();
    ...запомнить готовые карты в kept...
}
foreach (var (view, data) in datas)
{
    if (view != main && !Borrowers.Contains(view)) continue;
    data.RenderLightsWithShadows.Clear();
    foreach (var light in ...)
        if (kept.TryGetValue(light, out var map)) data.RenderLightsWithShadows[light] = map;   // (4)
}
```

1. Прошло больше `Every` (1000 / `ShadowsPerSecond` мс) — пора.
2. Появился свет, для которого карты ещё нет — пора.
3. Только тогда — настоящая перерисовка карт теней.
4. Иначе всем видам — **прошлые карты** (`kept`). Отражения (`Borrowers`) берут те же карты, а не рисуют свои.

Отражения — `PG.Rendering/Mirrors/Mirrors.cs`:

```csharp
bool same = pane.Pass.Drawn
         && pane.Seen == things.State          // никто в сцене не сдвинулся
         && pane.Eye == camera.ViewMatrix      // камера на том же месте
         && pane.Point == face.Point && pane.Normal == face.Normal      // зеркало там же
         && pane.Age++ < Longest;              // и не слишком давно (свет мог поменяться)
if (same) continue;                            // картинка прежняя — не рисовать
```

## 5. Не рисовать скрытое и выключенное

- **За стенами** — пирамида глубины прошлого кадра (`Animation/Occlusion.cs`, `Hidden` в `PgCulling`): кто дальше самой
  далёкой точки своей клетки — закрыт. Только камера идущей игры.
- **Выключенный проход** не собирает видимое: `if (!Enabled) return;` в `SidePass.Small.CollectCore` (глава 4).
- **Трава** не хранится вовсе: видеокарта каждый кадр растит пучки только вокруг камеры (`Views/GrassField.cs`).

## 6. Посчитать заранее и сохранить

| Что | Куда | Выигрыш |
|---|---|---|
| таблица кластеров света | `~/.cache/pg-engine/light` (`ClusterCache`) | 31 с → 1,5 с при старте |
| шейдеры | `Library/Shaders` проекта (`ShaderCache.cs`) | первые кадры без сборки |
| снимки импосторов | при первом показе модели, в фоне | |
| упрощённые сетки | при загрузке модели (`MeshSimplifier`, meshoptimizer) | |

## Как искать лишнюю работу у себя

1. «Профайлер»: упор — процессор или видеокарта.
2. Процессор: `views` — нет ли лишних видов и объектов; `CreateObjectNodes`, `PrepareEffectPermutations` каждый кадр —
   кто-то меняет `ModelComponent.Model` без нужды (нужен запас, как `Calm`).
3. Видеокарта: строка `тень:` — кто бросает тень; «Видеокарта: …» по частям.
4. После правки — те же счётчики и снимки «до/после».
