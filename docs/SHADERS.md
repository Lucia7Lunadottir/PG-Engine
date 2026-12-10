# Материалы и шейдеры

## Материал

Файл `.pgmat`. Создать: правая кнопка в «Проекте» → **Новый материал**.

| Поле | Что делает |
|---|---|
| `Style` | `Lit` — обычный свет, `Toon` — мультяшный, `Skin` — кожа и листья (Subsurface), `Cloth` — ткань, `Unlit` — без света |
| `NormalMap` | карта нормалей, как в Unity и Blender (зелёный канал вверх) |
| `Blend` | `Opaque`, `Cutout` (дырки), `Transparent`, `Additive` (светится поверх) |
| `Outline` | толщина обводки в точках экрана |
| `Stencil` | трафарет: `Write` оставляет след, `Inside` рисует только на нём, `Outside` — только мимо |
| `TwoSided` | видно с обеих сторон |
| `Shader` | свой шейдер; остальные поля тогда берутся из него |

## Материал на объекте

Материалы видны прямо в «Свойствах» объекта, под компонентами. **Поправишь там — изменятся все, у кого этот материал:** это один и тот же файл.

У модели в `Mesh Renderer` столько слотов, сколько в ней материалов. Слот сначала показывает материал самой модели. Перетащи в него другой — он поменяется только у этого объекта; Delete вернёт прежний.

## Мех

У материала раздел **Мех** (как Fur Shell в играх и Blender): `FurLength` — длина в метрах (0 — без меха), `FurDensity` —
сколько волосков на развёртку, `FurShells` — сколько оболочек (больше — плавнее, но дороже: 16 — хорошо, на Steam Deck 8),
`FurThickness` — толщина у корня, `FurShade` — насколько темнее у корня, `FurGravity` — провисание кончиков.
Цвет меха — цвет и картинка материала. Мех растёт и на моделях с костями (двигается вместе с ними), и на кубах и шарах.
Теней оболочки не бросают. Как устроено: модель рисуется ещё `FurShells` раз той же пачкой, каждая оболочка раздута
вдоль нормали (`TransformationSkinning`, `PgFurShell`), волоски вырезает встроенный шейдер (`Fur/FurShells.cs`).
Пока нет: меха пучками (Fur Geometry), ветра в мехе и кисти «причёсывания».

## Волосы и глаза

`Style` → **Hair** или **Eye**. У обоих `Look`: **Realistic** — как в жизни, **Painted** — как в Kingdom Hearts: тени на объект не падают,
свет мягкий, рисунок решает текстура. Toon при этом не меняется: это отдельный стиль.

**Hair.** Два блика вдоль пряди: первый (`HairShine`, `HairShineColor`, `HairShift`, `HairSharpness`) — цвета света,
второй (`HairSecond…`) — цвета волос и ниже по пряди. `HairBacklight` — сколько света проходит сквозь волосы, когда свет сзади.
`HairStrands` — вдоль какой оси развёртки идут пряди (V или U): касательные у модели не нужны. В Painted блик — ровное «кольцо».
Числа по умолчанию — как в шейдере волос из World without Time.

**Eye.** Картинка `Texture` — весь глаз: белок и радужка. `IrisCenterU`, `IrisCenterV`, `IrisSize` — где радужка на развёртке.
`IrisDepth` — насколько она глубже роговицы: сбоку смещается, как настоящая. `LimbalRing` — тёмное кольцо по краю.
`EyeShine` — блик роговицы; в Painted это чёткая точка.

Шейдеры: `PgHairLight`, `PgEyeLight`, `PgEyeColor` (`engine/src/PG.Rendering/Shaders`), поля — `CharacterLooks.cs`.

## Материал из кода

Как `renderer.material` в Unity. Первая правка даёт объекту личную копию материала: остальные, у кого тот же файл, не меняются.

```csharp
public partial struct Lamp : IComponent
{
    void Update(ObjectLink self, in Time time)       // self — сам объект с этим компонентом
    {
        self.MeshRenderer.Material.Emission = new Vector3(1, .8f, .3f);     // цвет — от 0 до 1
        self.MeshRenderer.Material.EmissionPower = 2 + MathF.Sin(time.Total * 3);
        self.MeshRenderer.Material.Set("Speed", 2);                       // число из Shader Graph
    }
}
```

Чужой объект — полем `public ObjectLink Bulb;`: перетащи его в «Свойствах», дальше `Bulb.MeshRenderer.Material.Color = …`.
Поля материала только записываются: прочитать их нельзя, системы идут в нескольких потоках. То же самое короче: `Renderer.Set(self, "Color", …)`.

| Поле | Что это |
|---|---|
| `Color`, `Emission` | цвет, `Vector3` от 0 до 1 |
| `Metallic`, `Roughness`, `EmissionPower`, `Opacity` | число |
| `Set("Имя", …)` (у `Renderer.Set` — `"Values.Имя"`) | число или цвет из Shader Graph: узел с этим именем |

`self.MeshRenderer.SetMaterial("Materials/Red.pgmat")` надевает другой материал целиком; личные правки при этом пропадают.

Шейдер не пересобирается: видеокарте уходят только новые числа, поэтому менять можно хоть каждый кадр.
Звать можно из любой системы: правки применяются в том же кадре, перед рисованием. Ошибку в имени поля покажет «Консоль».
`Opacity` делает непрозрачный материал прозрачным, это отдельный проход рисования.


## Shader Graph

1. Правая кнопка в «Проекте» → **Новый шейдер**, впиши имя. Двойной щелчок откроет его.
2. Там же → **Новый материал**. В его «Свойствах» выбери `Shader`, потом брось материал на объект.
3. На вкладке «Шейдеры» нажми пробел или правую кнопку: откроется поиск нод. Искать можно и по-русски: «шум», «стекло».
4. Тяни провод от кружка к кружку. Отпустишь в пустоте — поиск предложит подходящие ноды.

Если к входу ноды провод не подведён, число вписывается в «Свойствах»: например, `Scale` у Noise.

**Превью нод** показывают, что из ноды выходит. Выключаются галочкой справа вверху.

**Surface в материале.** У материала с шейдером видны все настройки его поверхности: блеск, свечение, прозрачность. Что поменяешь там, действует только на этот материал. Если ко входу Surface подведён провод, поле серое: значение решает граф. `EmissionPower` действует и с проводом: это сила свечения.

Объект в сцене меняется сразу. Открыть граф снова — двойной щелчок по файлу.

**Имя узла.** Впиши `Name` у Float, Color или Texture, и это поле появится в материале. Один шейдер — много материалов.

**Пример: бегущая вода.** `Texture` → `SampleTexture` → `Surface.Color`; к `SampleTexture.UV` подключи `Tiling` со `ScrollX` 0.1.

Ограничения: 64 числа и 8 картинок на шейдер. `SampleVAT` пока не работает.

**Стекло и вода.** У Surface поставь `Blend` = `Transparent`. `SceneColor` — что видно сквозь, `SceneDepth` — сколько метров до дна.

**Глаз.** `Refraction` → UV у `SampleTexture`: радужка окажется под роговицей. `IOR` 1.38, `Depth` подбери.

**Кирпич и камни.** `Parallax` с картой высот (белое — верх) → UV у остальных картинок. `Depth` — глубина в метрах.

**Тесселяция.** У Surface `Tessellation` — до скольких точек экрана дробить треугольники (8 — мелко). Видна вместе с `VertexOffset`. Дорогая: для Steam Deck не меньше 16.

**Земля.** `TerrainLayers` — доли четырёх слоёв краски: смешивай по ним свои картинки. Материал ставится в поле `Material` у Terrain (`TERRAIN.md`).

**Волны и ветер.** Вход `VertexOffset` двигает вершины в мире: `Time` → `Sine` → `Combine.G` → `VertexOffset`.

## Шейдер кодом

Правая кнопка в «Проекте» → **Новый шейдер → Кодом**. Появится `Shader.pgsl` с заготовкой; двойной щелчок
откроет его в редакторе кода. В материале он в том же списке `Shader`, с пометкой «код».

```hlsl
// Лава: бежит и светится
Properties
{
    Color Tint = #ff7a30;       // поля материала: один шейдер — много материалов
    Float Speed = 0.4;
    Texture Main = "lava.png";
    Normal Bumps;               // карта нормалей
}

Options
{
    Style = Lit;                // Lit, Toon, Skin, Cloth, Hair, Eye, Unlit
    Blend = Opaque;             // или Transparent
}

Surface
{
    float2 uv = UV + float2(Time * Speed, 0);
    float3 lava = Main.Sample(uv).rgb * Tint;
    Color = lava;
    Emission = lava * (1 + Noise(uv * 6));
    Normal = Bumps.Sample(uv);
    Roughness = 0.8;
}

Vertex
{
    Offset = float3(0, sin(Time + WorldPosition.x) * 0.05, 0);     // волна
}
```

Внутри `Surface` и `Vertex` — обычный HLSL: `float3`, `lerp`, `saturate`, `sin`, `if`, циклы. Без `return`.

| | |
|---|---|
| Выходы `Surface` | `Color`, `Normal`, `Metallic`, `Roughness`, `Emission`, `Alpha`; что не задано — берётся из материала |
| Выход `Vertex` | `Offset` — сдвиг вершины в мире, метры |
| Готовое | `Time`, `UV`, `WorldPosition`, `WorldNormal`, `ViewDirection` |
| Функции | `Noise(p)`, `Voronoi(p)`, `Checker(p)`, `Fresnel(сила)` (в `Vertex` — нет) |
| Что позади (только `Blend = Transparent`) | `SceneColor(сдвиг)` — картинка за поверхностью, `SceneDepth` — метров до дна |
| Картинка | `Main.Sample(uv)` — цвет и альфа; у `Normal` — сразу нормаль |

Ошибка в коде — объект станет розовым, а в «Консоли» строка вида `Lava.pgsl:21: Expected closing parenthesis`.
Поправила файл, вернулась в редактор — материал обновился сам.

Ограничения те же, что у графа: 64 числа и 8 картинок. Свечение кода Plasma пока не видит (у графа видит).

## Вода

**Создать → Мир → Вода** — объект с компонентом `Water`: плоскость 100 × 100 м мелкой сеткой, шейдер встроен в движок
(`engine/src/PG.Rendering/Shaders/Water.pgsl`, вид — `Views/WaterView.cs`). Файлов в проекте не нужно.
Размер — масштабом объекта.

| Поле | Что делает |
|---|---|
| `Shallow`, `Deep` | цвет на мелководье и в глубине |
| `Clarity` | на сколько метров видно дно |
| `WaveHeight`, `WaveLength`, `WaveSpeed` | большие волны: вершины двигаются |
| `Ripples`, `RippleSize` | мелкая рябь: только свет |
| `Refraction` | насколько рябь гнёт дно |
| `Foam`, `FoamWidth` | пена у берега: там, где до дна меньше `FoamWidth` метров |
| `Smoothness` | насколько вода зеркалит небо и солнце |

Волны бегут в «Сцене», когда нажата «Обновлять постоянно» над ней, и в игре.

## Где код

| Что | Файл |
|---|---|
| граф → код | `engine/src/PG.Core/Graphs/ShaderGraph.cs` |
| шейдер кодом → то же | `engine/src/PG.Core/Graphs/ShaderCode.cs`, в редакторе `editor/pg_editor/core/shader_code.py` |
| проверка и ошибки | `PG.Rendering/ShaderSources.cs` (`Check`), `GraphLook.Problems` |
| готовые функции | `engine/src/PG.Rendering/Shaders/PgGraphBase.sdsl.txt` |
| материал | `engine/src/PG.Rendering/Materials.cs` |
| слоты материалов | `editor/pg_editor/core/mesh_materials.py`, в движке `AssetLibrary.PartLook` |
| превью нод | `editor/pg_editor/core/graph_preview.py` |
| узлы в редакторе | `editor/pg_editor/data/shader_nodes.json` |
