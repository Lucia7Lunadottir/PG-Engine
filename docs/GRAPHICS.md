# Графика и шейдеры внутри движка

Для тебя: как устроена картинка в исходниках движка и как её менять. Шейдеры для игры (граф и `.pgsl`) —
в `SHADERS.md`; здесь — то, что под ними.

Шейдеры движка написаны на **SDSL** — это HLSL (язык шейдеров DirectX) плюс классы: шейдер наследует другие
шейдеры и переопределяет их методы, как класс в C#. Stride переводит его сам под Vulkan, DirectX и OpenGL.


## 1. Путь кадра

Всё собирает `engine/src/PG.EditorHost/Scene/SceneDrawing.cs` (конструктор — сверху вниз):

1. **Виды компонентов** (`PG.Rendering/Views`): каждый компонент сцены превращается в модели, свет, траву, частицы.
2. **Модели пачками** (`PG.Rendering/Animation`): одинаковые рисуются одним вызовом; кости и отбор видимого считает видеокарта
   (`ResidentCulling.cs`, шейдер `PgCulling`), что за стенами — `Occlusion.cs` (`PgDepth`).
3. **Тени** — `Shadows/CalmShadows.cs`: обёртка над тенями Stride (реже обновлять, общие для зеркал, «Без теней» в «Сцене»).
4. **Свет**: прямой — Stride; отражённый — Plasma (`LiveLight.cs`, шейдер `PgLive`) и запечённый (`ProbeLight.cs`, `PgProbeData`).
5. **Основной проход** — `ForwardRenderer` Stride: непрозрачное, потом прозрачное. Материалы собирает `Materials.cs`.
6. **Отражения** — `Mirrors/` (зеркала, SSR, `PgMirror`, `PgCapture`).
7. **Эффекты после кадра** — свечение, цвет, туман (`PostProcessingEffects` Stride и `DepthKeepingEffects`).
8. **Гизмо** редактора — `GizmoLayer.cs`, своим слоем поверх готового кадра.
9. **Увеличение картинки** (FSR) — `Upscaler.cs` (`PgFsrUp`, `PgFsrSharp`).
10. **Интерфейс** — `Interface/UiRenderer.cs` (`PgUi`).

Сколько времени уходит на каждый шаг на видеокарте — окно «Профайлер», строки «Видеокарта: …».


## 2. Где лежат шейдеры

`engine/src/PG.Rendering/Shaders/*.sdsl.txt` — 43 файла. Расширение `.txt`, чтобы сборщик Stride не трогал их сам:
они вшиваются в `PG.Rendering.dll` и подключаются при запуске (`ShaderSources.AddBuiltIn`).

**Шейдер с именем встроенного шейдера Stride заменяет его.** Так у нас свои `ToneMapShader`,
`TransformationSkinning` (кости на видеокарте), `ShadowMapReceiverDirectional` (каскады теней), `MaterialCelShadingLightDefault` (Toon).

Числа и картинки шейдеру передаёт C#. Для этого рядом с кодом класс **`ИмяШейдераKeys`**: поле с тем же именем,
что переменная в шейдере. Пример — `PgGrassKeys` в `Views/GrassField.cs` для `PgGrass.sdsl.txt`:

```hlsl
shader PgGrass : PgSight
{
    stage float4 Eye;                           // где камера
    stage RWStructuredBuffer<Row> Blades;       // пишет видеокарта
};
```

```csharp
public static class PgGrassKeys             // имя: ИмяШейдера + Keys — иначе Stride не свяжет
{
    public static readonly ValueParameterKey<Vector4> Eye = ParameterKeys.NewValue<Vector4>();
}
```


## 3. Рецепты

**Поправить, как выглядит материал** (Toon, кожа, волосы, глаза). Стиль материала выбирает `Materials.Describe`
(`PG.Rendering/Materials.cs`); свет стиля — шейдеры `MaterialCelShadingLightDefault`, `PgSkinLight`, `PgHairLight`,
`PgEyeLight`, `PgClothLight`. Поправила шейдер — `engine/build.sh`, проверь в «Сцене».

**Свой расчёт на видеокарте** (как трава): шейдер `shader PgЧто : ComputeShaderBase` с методом `Compute()`, в C#:

```csharp
shader ??= new ComputeEffectShader(context.RenderContext) { ShaderSourceName = "PgЧто", ThreadNumbers = new Int3(64, 1, 1) };
shader.Parameters.Set(PgЧтоKeys.Что, значение);
shader.ThreadGroupCounts = new Int3((count + 63) / 64, 1, 1);
using (GpuParts.Measure(context, GpuParts.Grass)) shader.Draw(context);     // и в профайлере видно, сколько стоит
```

Образцы: `Views/GrassField.cs`, `Views/Particles/GpuParticles.cs`, `LiveLight.cs`.

**Эффект по готовой картинке** (как FSR): `ImageEffectShader("PgЧто")`, `SetInput(0, откуда)`, `SetOutput(куда)`, `Draw(context)`.
Образец — `Upscaler.cs`.

**Поменять, как рисуется проход целиком** (каркас, без глубины, поверх всего): `PipelineProcessor` — он правит состояние
видеокарты для каждого рисуемого предмета. Образцы: `SceneLook.cs` (каркас в «Сцене»), `OnTop.cs` (гизмо сквозь стены).

**Новый компонент, который виден**: класс-вид в `PG.Rendering/Views` (интерфейс `IComponentView`: `Component`, `Show`),
строка в списке видов в `SceneDrawing`, поля — в `editor/pg_editor/data/components.json`.


## 4. Если не работает

- Шейдер не собрался — Stride пишет ошибку с файлом и строкой; движок в редакторе перезапустится, в «Консоли» — текст.
  Шейдер кодом из игры (`.pgsl`) проверяется заранее и движок не роняет.
- Картинка чёрная или розовая — не тот ключ: имя класса `…Keys` или поля не совпало с шейдером.
- Медленно — «Профайлер»: видеокарта по частям кадра, вверху — во что упирается кадр.
- Проверить без окна — тест с движком (`editor/tests/test_engine.py`, функция `shoot`): снимок кадра и цвета точек.

Учиться SDSL: документация Stride, раздел «Shading language» (наследование, `stage`, `streams`, `compose`).
Сам HLSL — документация Microsoft «HLSL reference».
