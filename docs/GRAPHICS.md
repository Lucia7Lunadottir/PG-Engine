# Графика и шейдеры внутри движка

Для тебя: как устроена картинка в исходниках движка и как её менять, и как добавить в движок свой шейдер
(разделы 2–4). Шейдеры для игры (граф и `.pgsl` в папке проекта) — в `SHADERS.md`; здесь — то, что под ними.

Шейдеры движка написаны на **SDSL** — это HLSL (язык шейдеров DirectX) плюс классы: шейдер наследует другие
шейдеры и переопределяет их методы, как класс в C#. Stride переводит его сам под Vulkan, DirectX и OpenGL.


## 1. Путь кадра

Всё собирает `engine/src/PG.EditorHost/Scene/SceneDrawing.cs` (конструктор — сверху вниз):

1. **Виды компонентов** (`PG.Rendering/Views`): каждый компонент сцены превращается в модели, свет, траву, частицы.
2. **Модели пачками** (`PG.Rendering/Animation`): одинаковые рисуются одним вызовом; кости и отбор видимого считает видеокарта
   (`ResidentCulling.cs`, шейдер `PgCulling`), что за стенами — `Occlusion.cs` (`PgDepth`).
3. **Тени** — `Shadows/CalmShadows.cs`: обёртка над тенями Stride (реже обновлять, общие для зеркал, «Без теней» в «Сцене»).
4. **Небо Atmosphere** — `Views/AtmosphereSky.cs` (`PgAtmosphere`): в начале кадра, только когда сдвинулось солнце.
   **Свет**: прямой — Stride; отражённый — Plasma (`LiveLight.cs`, шейдер `PgLive`) и запечённый (`ProbeLight.cs`, `PgProbeData`).
5. **Основной проход** — `ForwardRenderer` Stride: непрозрачное, потом прозрачное. Материалы собирает `Materials.cs`.
6. **Отражения** — `Mirrors/` (зеркала, SSR, `PgMirror`, `PgCapture`).
7. **Эффекты после кадра** — свечение, цвет, туман (`PostProcessingEffects` Stride и `DepthKeepingEffects`). Первым —
   сглаживание TAA (`TemporalAntialiasing.cs`, `PgTemporal`), если в Quality выбрано `Antialiasing = TAA`. До него и до лучей
   тумана — звёзды поверх неба (`Views/SkyLayers.cs`, `PgSkyLayers`).
8. **Гизмо** редактора — `GizmoLayer.cs`, своим слоем поверх готового кадра.
9. **Увеличение картинки** (FSR) — `Upscaler.cs` (`PgFsrUp`, `PgFsrSharp`).
10. **Интерфейс** — `Interface/UiRenderer.cs` (`PgUi`).

Сколько времени уходит на каждый шаг на видеокарте — окно «Профайлер», строки «Видеокарта: …».


## 2. Новый шейдер в движке: куда класть

1. Создай файл `engine/src/PG.Rendering/Shaders/PgЧто.sdsl.txt`.

2. Внутри — `shader PgЧто : …`. **Имя шейдера = имя файла** без `.sdsl.txt`, буква в букву.
   Иначе Stride его не найдёт: «shader PgЧто not found».

3. Больше никуда вписывать не надо. Все `Shaders/*.sdsl.txt` сами вшиваются в `PG.Rendering.dll`
   (строка `EmbeddedResource` в `PG.Rendering.csproj`), при запуске их отдаёт Stride `ShaderSources.AddBuiltIn`.

4. Числа и картинки шейдеру даёт C#: класс **`PgЧтоKeys`** с полями, названными как переменные в шейдере (ниже).

5. Подключить шейдер в C# — по одному из рецептов раздела 4.

6. `engine/build.sh`, перезапустить редактор, проверить в «Сцене» и тестом (раздел 5).

Расширение `.txt` нужно, чтобы сборщик Stride не схватил файл сам и не поспорил с нашим.

**Файл с именем встроенного шейдера Stride заменяет его.** Так у нас свои `ToneMapShader`,
`TransformationSkinning` (кости на видеокарте), `ShadowMapReceiverDirectional` (каскады теней),
`MaterialCelShadingLightDefault` (Toon), `LightSimpleAmbient` (свет от точек). Такие файлы меняют всё сразу —
осторожно. Новый свой шейдер называй с `Pg`, чтобы случайно ничего не заменить.

### Шейдер кодом (`.pgsl`), встроенный в движок

Так сделана вода: `Shaders/Water.pgsl`, язык тот же, что у шейдеров кодом в игре (`SHADERS.md`, «Шейдер кодом»).
Такой файл тоже вшивается сам; читает его вид компонента:

```csharp
private static readonly Lazy<ShaderGraph> Shader = new(() =>
{
    using var stream = typeof(WaterView).Assembly.GetManifestResourceStream("Water.pgsl")!;
    return ShaderCode.Read(new StreamReader(stream).ReadToEnd(), []) ?? throw new InvalidDataException("Water.pgsl");
});
// в Show: new MaterialLook { Graph = new GraphLook(Shader.Value, числа, []), Style = "Lit", ... } → materials.Create(look)
```

Это самый простой путь для нового материала: свет, тени, туман, отражения уже работают, писать SDSL не нужно.
Образец целиком — `Views/WaterView.cs`.


## 3. Как писать на SDSL

SDSL — это HLSL плюс классы. Всё, что внутри методов, — обычный HLSL: `float3`, `lerp`, `saturate`, `if`, `for`.

```hlsl
// PgЧто.sdsl.txt — что делает, одной-двумя строками
shader PgЧто : ImageEffectShader            // наследует, как класс в C#; через запятую — несколько
{
    stage float4 PgStrength;                // число из C#: PgЧтоKeys.PgStrength

    float Light(float3 c)                   // свой метод
    {
        return dot(c, float3(0.2126f, 0.7152f, 0.0722f));
    }

    stage override float4 Shading()         // переопределяет метод родителя
    {
        float4 c = Texture0.Sample(LinearSampler, streams.TexCoord);
        return float4(lerp(c.rgb, Light(c.rgb).xxx, PgStrength.x), c.a);
    }
};
```

| Слово | Что значит |
|---|---|
| `shader A : B, C` | `A` получает всё из `B` и `C` |
| `override` | заменить метод родителя; `base.Метод()` — вызвать родительский |
| `stage` | одна общая копия на весь собранный шейдер. Переменные из C# и `override` у методов родителя пиши со `stage` |
| `streams.Имя` | данные точки, которые идут через весь шейдер: `streams.TexCoord`, `streams.PositionWS`, `streams.normalWS`, `streams.DispatchThreadId` |
| `compose ComputeColor x;` | гнездо: сюда C# вставит другой шейдер (так собираются материалы) |
| `cbuffer PerMaterial { … }` | числа материала (у каждого материала свои); картинки — в `rgroup PerMaterial { … }` |

Числа передаются как `float4`, даже если нужно одно: так меньше путаницы с выравниванием у видеокарты.
Одно число — `PgStrength.x`.

### Ключи в C#

```csharp
public static class PgЧтоKeys              // имя: ИмяШейдера + Keys — иначе Stride не свяжет
{
    public static readonly ValueParameterKey<Vector4> PgStrength = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgPicture = ParameterKeys.NewObject<Texture>();
}
```

**Имя класса и полей должно совпасть с шейдером.** Не совпало — ошибки не будет, в шейдер придёт ноль
(картинка чёрная или белая).

**Ключ материала ставь сразу, когда материал создаётся**, хотя бы заглушкой (`materials.White`).
Stride запоминает список параметров материала при первом рисовании; ключ, добавленный позже, молча
пропускается. На этом спотыкалось отражение воды (11.12).


## 4. Рецепты: четыре вида шейдеров

**а) Часть материала** — цвет или свет поверхности (глаза, земля, Toon). Шейдер:

```hlsl
shader PgЧто : ComputeColor, Texturing        // Texturing даёт streams.TexCoord
{
    cbuffer PerMaterial { stage float4 PgTint; }
    override float4 Compute() { return float4(PgTint.rgb, 1); }
};
```

В C# — в `Materials.Describe` или рядом (образец — `CharacterLooks.cs`, глаза):

```csharp
parts.Diffuse = new MaterialDiffuseMapFeature(new ComputeShaderClassColor { MixinReference = "PgЧто" });
// после создания материала:
foreach (var pass in material.Passes) pass.Parameters.Set(PgЧтоKeys.PgTint, new Vector4(1, .5f, .2f, 1));
```

Свет стиля (как ложится свет) — шейдеры `MaterialCelShadingLightDefault`, `PgSkinLight`, `PgHairLight`,
`PgEyeLight`, `PgClothLight`.

**б) Эффект по готовой картинке** (как FSR, лучи тумана): шейдер `: ImageEffectShader`, метод
`stage override float4 Shading()`. Картинки — `Texture0`, `Texture1`…, точка — `streams.TexCoord`,
размер точки — `Texture0TexelSize`. В C#:

```csharp
effect ??= new ImageEffectShader("PgЧто") { DepthStencilState = DepthStencilStates.None };
effect.Parameters.Set(PgЧтоKeys.PgStrength, new Vector4(.5f));
effect.SetInput(0, откуда);
effect.SetOutput(куда);
effect.Draw(context);
```

Образцы: `Upscaler.cs`, `Views/FogRays.cs`, `Mirrors/SideStore.cs`.

**в) Свой расчёт на видеокарте** (трава, частицы, отбор видимого): шейдер `: ComputeShaderBase`, метод
`override void Compute()`, номер потока — `streams.DispatchThreadId`. В C#:

```csharp
shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgЧто", ThreadNumbers = new Int3(64, 1, 1) };
shader.Parameters.Set(PgЧтоKeys.Что, значение);
shader.ThreadGroupCounts = new Int3((count + 63) / 64, 1, 1);
using (GpuParts.Measure(context, GpuParts.Grass)) shader.Draw(context);     // и в профайлере видно, сколько стоит
```

Образцы: `Views/GrassField.cs`, `Views/Particles/GpuParticles.cs`, `LiveLight.cs`.

**г) Поменять, как рисуется проход целиком** (каркас, без глубины, поверх всего): `PipelineProcessor` — он правит
состояние видеокарты для каждого рисуемого предмета. Образцы: `SceneLook.cs` (каркас в «Сцене»), `OnTop.cs` (гизмо сквозь стены).

**Новый компонент, который виден**: класс-вид в `PG.Rendering/Views` (интерфейс `IComponentView`: `Component`, `Show`),
строка в списке видов в `SceneDrawing`, поля — struct с `[AddComponentMenu]` в `engine/src/PG.Game/Components/`. Подробнее — `docs/dev/engine/4-frame.md`, «Новый компонент, который рисуется».


## 4а. Сглаживание TAA (23.12)

Включается в «Настройки» → Quality → Antialiasing → **TAA** (вместо MSAA ×2/×4/×8). Только в игре: в окне «Сцена»
редактора картинка остаётся как была, чтобы гизмо и линии не дрожали.

Как устроено (`PG.Rendering/TemporalAntialiasing.cs`, шейдер `PgTemporal`):

1. Перед кадром камера сдвигается на долю точки (последовательность Халтона, 8 шагов). Край предмета попадает
   в точку экрана то так, то иначе.
2. После непрозрачного и прозрачного, до свечения и цвета, кадр смешивается с прошлым итогом: 10 % нового, 90 % старого.
3. Прошлый итог берётся там, где эта точка мира была в прошлом кадре (по глубине и двум матрицам камеры), и читается
   кривой Catmull-Rom — простое смешивание соседей мылило бы картинку каждый кадр.
4. Прошлый цвет не может уйти дальше разброса цветов 3×3 соседей сейчас — так от ушедшего предмета не тянется след.

Цена на её сцене Main: 0,25 мс видеокарты в Full HD. Что можно улучшить: скорости точек для анимации и травы
(сейчас ноги на бегу чуть мягче), резкость после TAA. Сравнить качество без правки проекта: переменная окружения
`PG_QUALITY='{"Antialiasing":"TAA"}'` при запуске редактора.

## 4б. Размытие в движении (23.12)

Компонент **Post Processing → Motion Blur**, от 0 до 1: доля кадра, за которую копится след (1 — затвор 360°). Только
в игре и при включённой постобработке. Идёт сразу после TAA, до свечения и цвета (`PG.Rendering/MotionBlur.cs`,
шейдер `PgMotionBlur`): точка смазывается по 12 выборкам вдоль пути, который прошла по экрану за кадр. Путь — по глубине
и матрицам камеры этого и прошлого кадра, след не длиннее 5 % экрана. Цена на Main вместе с проходом скоростей — 0,14–0,15 мс видеокарты.

**Свои скорости движущихся копий** (`MotionVectors.cs`, шейдер `PgMotionOutput`): пони, бегущая вместе с камерой, на экране
стоит и остаётся чёткой, а земля под ней смазывается. У каждой копии пачки теперь 10 строк данных вместо 7: последние три —
её место в прошлом кадре (`InstanceData.PastX/Y/Z`, пишет `BatchedModel.Remember`). Шейдер пачек считает точку в той же позе
на прошлом месте (`PgPastWS`), маленький проход после кадра — без света и материалов, только для непрозрачных копий пачек,
по глубине самого кадра — пишет сдвиг. Земля, лес и трава неподвижны: их скорость — по камере. Движение ног внутри
позы пока не учитывается (поза прошлого кадра не хранится). Проверено на Main: без прохода пони при повороте смазана, с ним — чёткая.

Скорости Stride (`MeshVelocity`) не подходят: пачки рисуются одним вызовом на много копий, а Stride берёт одну матрицу
на вызов — скорости выходят неверные, а первое включение стоило 9,5 с пересборки шейдеров.

## 5. Если не работает

- Шейдер не собрался — Stride пишет ошибку с файлом и строкой; движок в редакторе перезапустится, в «Консоли» — текст.
  Шейдер кодом из игры (`.pgsl`) проверяется заранее и движок не роняет.
- Картинка чёрная или розовая — не тот ключ: имя класса `…Keys` или поля не совпало с шейдером.
- Медленно — «Профайлер»: видеокарта по частям кадра, вверху — во что упирается кадр.
- Проверить без окна — тест с движком (`editor/tests/test_engine.py`, функция `shoot`): снимок кадра и цвета точек.

Учиться SDSL: документация Stride, раздел «Shading language» (наследование, `stage`, `streams`, `compose`).
Сам HLSL — документация Microsoft «HLSL reference».
