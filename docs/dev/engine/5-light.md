# 5. Свет и материалы — по формулам из кода

Цвет точки = **сколько света к ней пришло** × **как поверхность его отражает**. Свет бывает **прямой** (от лампы или
солнца прямо в точку) и **отражённый** (отскочил от стен и земли — без него в тени всё чёрное). Ниже — как это
посчитано у нас, по формулам из кода.

## 1. Лампа в сцене → свет Stride

`PG.Rendering/Views/LightView.cs` — вид компонента `Light` (как вода в главе 4):

```csharp
public void Show(Entity entity, ComponentReader c)
{
    var color = new ColorRgbProvider(Tint(c).ToColor());                       // (1)
    var kind = c.Text("Type", "Directional");
    bool shadows = c.Bool("CastShadows", true) && Quality.Now.Shadows != "Off"; // (2)
    float range = Math.Max(.1f, c.Float("Range", 12f));
    ILight light = kind switch                                                  // (3)
    {
        "Point" => Point(color, range, shadows),
        "Spot" => Spot(color, range, c.Float("Angle", 45f), c.Float("Softness", .3f), shadows),
        _ => Sun(color, shadows),
    };
    entity.Add(new LightComponent { Type = light, Intensity = Power(c, kind) });   // (4)
}
```

1. Цвет: обычный или фильтр поверх **температуры** в кельвинах (`Tint`).
2. Тень — если включена у лампы **и** в настройках качества.
3. Вид света — готовые классы Stride.
4. Сила — по единицам:

```csharp
public static float Power(ComponentReader c, string kind)
{
    float value = Math.Max(0f, c.Float("Intensity", 1f));
    var units = c.Text("Units", "Engine");
    if (units == "Engine") return value * (kind == "Directional" ? SunPower : LampPower);   // наши: 1 — обычное солнце
    units = kind == "Directional" ? "Lux" : units == "Lux" ? "Candela" : units;            // у солнца — люксы, у лампы — канделы
    return LightPhysics.Exposed(value, units, Ev100) * Calibration;                        // физические — через экспозицию
}
```

В настоящих единицах полдень — 100 000 люкс, лампа — сотни кандел: разница в тысячи раз. Экспозиция (`Ev100`) делает из
этого цвета экрана, как камера.

Солнце с тенью:

```csharp
private static LightDirectional Sun(ColorRgbProvider color, bool shadows)
{
    var sun = new LightDirectional { Color = color };
    sun.Shadow.Enabled = shadows;
    sun.Shadow.BiasParameters.DepthBias = .003f;          // (1)
    sun.Shadow.Size = Quality.Now.Shadows == "Low" ? LightShadowMapSize.Medium : LightShadowMapSize.Large;   // (2)
    sun.Shadow.Filter = new LightShadowMapFilterTypePcf { FilterSize = LightShadowMapFilterTypePcfSize.Filter5x5 };   // (3)
    return sun;
}
```

1. **Сдвиг глубины тени.** Карта теней хранит глубину с ограниченной точностью: без сдвига поверхность затеняет сама
   себя полосами («acne»). Слишком большой сдвиг — тень отрывается и пропускает свет. У нас был 0,01 — солнце светило
   в комнату у края крыши; стал 0,003.
2. Размер: солнце берёт четверть общей карты теней 4096² (`LampShadowLimit`).
3. **PCF 5×5**: проверить 25 соседних точек карты и усреднить — край тени мягкий, а не лесенкой.

## 2. Прямой свет: формула

`PG.Core/Baking/LampShine.cs`, `Direct` — сколько прямого света доходит до точки `at` с нормалью `normal`:

```csharp
for (int i = 0; i < lamps.Count; i++)                          // (1)
{
    var lamp = lamps[i];
    Vector3 way = -lamp.Way;                                    // (2) солнце: направление одно на весь мир
    float far = Infinity, power = 1;
    if (lamp.Range > 0)                                         // лампа
    {
        way = lamp.Place - at;
        far = way.Length();
        if (far >= lamp.Range || far < 1e-4f) continue;         // (3)
        way /= far;
        power = LightBaker.Fading(far, lamp.Range);             // (4)
        if (lamp.CosOuter > -1)                                 // прожектор
        {
            float edge = Math.Clamp((Vector3.Dot(-way, lamp.Way) - lamp.CosOuter) / Math.Max(1e-4f, lamp.CosInner - lamp.CosOuter), 0, 1);
            power *= edge * edge;                               // (5)
        }
    }
    float facing = Vector3.Dot(way, normal);                    // (6)
    if (facing <= 0 || power <= 0 || tree.Blocked(at, way, far - Skin)) continue;   // (7)
    sum += lamp.Color * (power * facing);                       // (8)
}
```

1. По номеру, а не `foreach`: `foreach` по `IReadOnlyList` создаёт объект на каждый вызов, а зовут это на каждую точку
   каждого кластера — было 70–80 МБ мусора в секунду и рывки (14.12, «Кто сорит»).
2. Солнце далеко: лучи параллельны, направление одно.
3. Дальше радиуса лампы — света нет.
4. **Затухание** с расстоянием (`LightBaker.Fading`):

   ```csharp
   public static float Fading(float far, float range)
   {
       float near = MathF.Min(range * .1f, .5f), edge = Math.Clamp(1 - MathF.Pow(far / range, 4), 0, 1);
       return edge * edge / MathF.Max(far * far, near * near);
   }
   ```

   `1 / far²` — физика: свет расходится по сфере, площадь растёт как квадрат расстояния. `edge²` — плавно сводит к нулю
   у `Range`, чтобы не было резкой границы. `near` — у самой лампы не делить на почти ноль (иначе бесконечная яркость).
5. **Конус прожектора**: внутри `CosInner` — полная сила, снаружи `CosOuter` — ноль, между — плавно (квадрат — мягче
   край).
6. **Закон Ламберта**: свет, падающий наискось, размазан по большей площади. `dot(направление на свет, нормаль)` =
   косинус угла: 1 — свет прямо в лицо, 0 — вдоль поверхности.
7. Спиной к свету, ноль силы или **луч упёрся в стену** (`tree.Blocked` — луч по дереву треугольников сцены) — тень.
   `Skin` — чуть не доходя до лампы, чтобы не упереться в саму лампу.
8. Сумма по всем лампам.

## 3. Отражённый свет: кластеры

Честно — из каждой точки лучи во все стороны, много отскоков. Дорого и шумит. У нас по-другому (`PG.Core/Baking`):

1. Неподвижный мир разбит на **кластеры** — кусочки поверхности (`ClusterBuilder`).
2. Один раз лучами считается **таблица связей**: какой кластер какой видит и с каким весом (`ClusterLinks`). Это и
   есть «таблица кластеров» — сначала грубая (~2 с до света), потом точная в стороне; на диск не пишется (22.12).
3. Дальше свет решается **без лучей** — суммой по таблице. `PG.Core/Baking/ClusterSolver.cs`:

```csharp
public void Solve(IReadOnlyList<BakeLamp> lamps, Vector3 top, Vector3 horizon, Vector3 ground, CancellationToken stop = default)
{
    var asked = (top, horizon, ground, Denoise);
    if (solved == asked && lamps.SequenceEqual(solvedLamps)) return;                 // (1)
    Parallel.For(0, scene.Fine, ..., c =>                                             // (2)
    {
        var sum = Vector3.Zero;
        for (int p = 0; p < ClusterScene.LightSamples; p++)
            sum += LampShine.Direct(scene.Tree, lamps, scene.LightPoints[c * ClusterScene.LightSamples + p], scene.Normals[c]);
        direct[c] = sum / ClusterScene.LightSamples;
    });
    Array.Clear(light, 0, scene.SkyTop);
    (light[scene.SkyTop], light[scene.SkyTop + 1], light[scene.SkyTop + 2]) = (top, horizon, ground);   // (3)
    for (int bounce = 0; bounce <= Bounces; bounce++)                                 // (4)
    {
        Parallel.For(0, scene.Fine, ..., c =>
            next[c] = scene.Glow[c] + scene.Albedo[c] * (direct[c] + Gather(links, c, light)));   // (5)
        next.CopyTo(light, 0);
        Parents();
    }
    Smooth(next);                                                                     // (6)
    (solved, solvedLamps) = (asked, [.. lamps]);
}

private static Vector3 Gather(ClusterLinks links, int row, Vector3[] light)
{
    var sum = Vector3.Zero;
    for (int k = links.Start[row]; k < links.Start[row + 1]; k++)
        sum += light[links.Target[k]] * links.Weight[k].W;                            // (7)
    return sum;
}
```

1. Лампы и небо те же — свет тот же, не считать.
2. Прямой свет каждого кластера — среднее по нескольким его точкам (формула раздела 2), на всех ядрах.
3. Небо — три «кластера»: верх, горизонт, низ. Свет неба входит в сумму, как свет стен.
4. `Bounces` = 3 отскока.
5. **Главная формула**: свет кластера = своё свечение + цвет поверхности × (прямой свет + свет, пришедший от тех, кого
   он видит). Каждый проход добавляет один отскок.
6. Сгладить с соседями на той же поверхности (не сквозь стену) — без пятен у прожектора.
7. Свет от видимых: сумма света каждого × вес связи из таблицы. Таблица — **разреженная строка** (CSR): у кластера
   `row` связи с `Start[row]` по `Start[row+1]`.

Почему так быстро: лучи пускаются **один раз** при построении таблицы; передвинули лампу — только суммы, доли секунды,
без шума. Передвинули **стену** — таблицу строить заново (тогда временно работают лучи видеокарты Plasma,
`docs/dev/updates/6-land-light.md`).

4. Объекты берут свет у **точек сетки** вокруг камеры (`ProbeLight`, шейдер `PgProbeData`); точка — сумма света
   кластеров, которые она видит, с весами (`ClusterSolver.Point`).

## 4. Материал: как поверхность отражает

Материал — `MaterialLook` → `Materials.Create` (`PG.Rendering/Materials.cs`). PBR-свойства:

| Поле | Что делает |
|---|---|
| `Color` (albedo) | цвет вещества — тот самый `Albedo` в формуле кластеров |
| `Metallic` | 0 — пластик, дерево: блик белый; 1 — металл: блик цветной, рассеянного нет |
| `Roughness` | 0 — зеркало: блик маленький и яркий; 1 — матовый |
| `EmissionPower` | своё свечение — `Glow` в формуле кластеров; яркие светящиеся материалы светят как лампы |

Мультяшного режима (свет ступенькой через полоску-градиент) у материала **пока нет**; заготовки Stride для него —
`Shaders/MaterialSurfaceShadingDiffuseCelShading.sdsl.txt`, `MaterialCelShadingLightDefault.sdsl.txt`.

## Как сделать своё

- **Новый вид лампы или поле лампы** — `LightView.Show` (Stride) и `BakeLamp` + `LampShine.Direct` (кластеры): иначе
  прямой свет на экране и отражённый разойдутся.
- **Свет темнее или светлее** — формула 5 раздела 3: `Albedo`, `Bounces`, `Gather`; проверить на одной и той же сцене.
- **Тени полосами** — `DepthBias` (больше); **свет просачивается у края** — меньше.

## Проверить

- Снимки одной точки до и после — свет проверяется глазами.
- «Профайлер»: «Свет: пересборок, порций, пересборка идёт», «Видеокарта: живой свет Plasma», «Видеокарта: тени».
- Тесты: `engine/tests/PG.Core.Tests/ClusterLightTests.cs`.
