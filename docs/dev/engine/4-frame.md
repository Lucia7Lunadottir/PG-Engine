# 4. Кадр целиком: как Stride собирает кадр и как мы встраиваем своё

Кадр — несколько **проходов** по сцене в строгом порядке: тени → отражения → глубина → непрозрачное → небо →
прозрачное → постобработка → увеличение → интерфейс. Порядок и состав проходов у Stride задаёт `GraphicsCompositor`.
Ниже — как мы его собираем и как в него встраивается своё, на коде.

## 1. Слова Stride, без которых код не читается

| Слово | Что это | Пример у нас |
|---|---|---|
| `GraphicsCompositor` | дерево «кто рисует кадр» | собирается в `SceneDrawing` |
| `SceneRenderer` | узел дерева: рисует что-то за кадр | `ForwardRenderer` (основной), `Upscaler`, `SidePass.Small` |
| `RenderView` | взгляд: камера + список видимых объектов | камера, каскад тени, плоскость отражения |
| `RenderStage` | проход: «глубина», «непрозрачное», «прозрачное», «тень» | наш `DepthPrepass`, `FogRays` |
| `RenderStageSelector` | решает, в какие проходы попадает объект | `DepthPrepass.Selector` |
| `PipelineProcessor` | правит состояние видеокарты для прохода (глубина, смешивание) | `DepthPrepass.Look` |
| `SubRenderFeature` | добавляет свои данные шейдерам при подготовке | `ProbeLightFeature`, `DepthPrepass.Dissolving` |
| `RenderGroup` | номер группы у модели: кто её видит | 20 — стёкла, 30 — только тень (`docs/dev/updates/7-graphics.md`) |

## 2. Сборка кадра: `SceneDrawing`

`PG.EditorHost/Scene/SceneDrawing.cs`, конструктор:

```csharp
Compositor = GraphicsCompositorHelper.CreateDefault(true);           // (1)
var prepass = DepthPrepass.Replace(Compositor);                       // (2)
Compositor.Game = upscaler = new Upscaler(Compositor.Game);           // (3)
occlusion = GpuAnimationFeature.AddTo(Compositor, probes, live);      // (4)
gizmos = new GizmoLayer(device);
gizmos.AddTo(Compositor);                                             // (5)
prepass.AddTo(Compositor);                                            // (6)
rays.AddTo(Compositor);                                               // (7)
var forward = (ForwardRenderer)Compositor.SingleView;
effects = new DepthKeepingEffects((PostProcessingEffects)forward.PostEffects, occlusion, assets.Materials.Screen, gizmos, rays);
forward.PostEffects = effects;                                        // (8)
shadows = Calm(Compositor);                                           // (9)
mirrors = new Mirrors(device, scene, View, assets, Compositor, forward, occlusion, shadows, gizmos);   // (10)
```

1. Стандартный кадр Stride: тени, непрозрачное, прозрачное, постобработка. Дальше мы его меняем.
2. Основной `ForwardRenderer` заменяется нашим, с проходом глубины (раздел 4).
3. Всё дерево оборачивается увеличителем FSR: игра рисуется меньше экрана и увеличивается.
4. Наш шейдер вершин, пачки, отбор на видеокарте, свет из точек (главы 3, 5, 6).
5. Слой гизмо (группа 21) поверх кадра.
6. Подключить проход глубины к моделям. **Порядок важен**: после (4) и (5) — их группы уже вычтены из непрозрачных.
7. Лучи в тумане — свой проход.
8. Постобработка Stride в нашей обёртке: по пути сохраняет глубину для «что за стенами».
9. Тени Stride в нашей обёртке `CalmShadows` (как часто, как далеко).
10. Отражения — свои виды перед кадром.

Виды компонентов — список в том же конструкторе:

```csharp
View = new SceneView(scene,
[
    new MeshView(primitives, assets, lods, Batches),
    new LightView(),
    lands, grass, Trees,
    new ScatterView(Trees, lands),
    Particles, Effects, baked,
    new SkyView(device, probes, fog, assets.Find),
    new WaterView(primitives, assets.Materials),
]);
```

## 3. Компонент → модель Stride: `IComponentView`

`PG.Rendering/IComponentView.cs`:

```csharp
public interface IComponentView
{
    string Component { get; }                                  // имя компонента в файле сцены
    void Show(Entity entity, ComponentReader values);          // добавить объекту Stride то, что его рисует
}
```

`SceneView` при каждой правке зовёт `Show` у видов, чьи компоненты есть у объекта, и запоминает, что добавилось
(`PG.Rendering/SceneView.cs`):

```csharp
if (parts.Remove((id, view), out var gone))                    // (1)
    foreach (var part in gone)
        entity.Remove(part);
if (!record.Components.TryGetValue(view.Component, out var values)) continue;
var before = entity.Components.ToHashSet();
view.Show(entity, new ComponentReader(values));                // (2)
parts[(id, view)] = entity.Components.Where(c => !before.Contains(c)).ToArray();   // (3)
```

1. Убрать то, что этот вид добавил в прошлый раз.
2. Показать заново по новым значениям.
3. Запомнить, что добавилось, — чтобы в следующий раз убрать именно это.

Пример вида — вода (`PG.Rendering/Views/WaterView.cs`):

```csharp
public void Show(Entity entity, ComponentReader c)
{
    var graph = Shader.Value;                                                         // (1)
    var values = graph.Values.Select(v => v.IsColor
        ? Linear(c.Color(v.Name, new Vector3(v.Value.X, v.Value.Y, v.Value.Z)))
        : new Vector4(c.Float(v.Name, v.Value.X))).ToArray();                         // (2)
    var look = new MaterialLook { Graph = new GraphLook(graph, values, []), Style = "Lit",
                                  Blend = "Transparent", Roughness = .05f, EmissionPower = 1 };   // (3)
    var model = new Model();
    var mesh = new Mesh(primitives.Get("Water")) { MaterialIndex = 0 };              // (4)
    model.Meshes.Add(mesh);
    model.Materials.Add(materials.Create(look));                                      // (5)
    entity.Add(new ModelComponent(model) { IsShadowCaster = false, RenderGroup = Mirrors.SidePass.Glass });   // (6)
}
```

1. Шейдер воды — шейдер кодом, собран один раз.
2. Поля компонента (`Shallow`, `Deep`, `Clarity`…) → значения шейдера. Цвета — в **линейный** цвет: свет считается
   в линейном, а в «Свойствах» цвет sRGB (иначе бледно).
3. Всё, что видно в материале, — `MaterialLook`. Одинаковый look → тот же материал из кэша (`Materials.Create`).
4. Сетка — готовая плоскость.
5. Материал.
6. Вода не бросает тень и лежит в группе «стёкла» (20): в снимок отражения сама вода не попадает — иначе отражала бы
   себя.

Не больше **одного** `ModelComponent` на объект — второй ломает загрузку всей сцены (`docs/dev/PITFALLS.md`, «Stride»).

## 4. Свой проход: как сделан проход глубины

`PG.Rendering/DepthPrepass.cs`. Зачем: в лесу за одной точкой экрана десяток листьев; сначала дёшево пишем только
глубину, потом дорогой свет считается только для ближних.

### а) Заменить основной рендерер своим

```csharp
public static DepthPrepass Replace(GraphicsCompositor compositor)
{
    var from = (ForwardRenderer)compositor.SingleView;
    var own = new DepthPrepass                               // наш — наследник ForwardRenderer
    {
        Clear = from.Clear,
        OpaqueRenderStage = from.OpaqueRenderStage,          // те же проходы, что у стандартного
        TransparentRenderStage = from.TransparentRenderStage,
        PostEffects = from.PostEffects, MSAALevel = from.MSAALevel,
    };
    foreach (var shadow in from.ShadowMapRenderStages) own.ShadowMapRenderStages.Add(shadow);
    compositor.SingleView = own;
    if (compositor.Game is SceneCameraRenderer camera) camera.Child = own;
    return own;
}
```

### б) Новый проход и кто в него попадает

```csharp
private readonly RenderStage stage = new("DepthPrepass", "DepthPrepass") { SortMode = new FrontToBackSortMode() };   // (1)

public void AddTo(GraphicsCompositor compositor)
{
    ShaderMixinManager.Register("ZPrepass", new Caster());                 // (2)
    compositor.RenderStages.Add(stage);
    foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
    {
        var opaque = feature.RenderStageSelectors.OfType<MeshTransparentRenderStageSelector>()
            .First(s => s.OpaqueRenderStage == OpaqueRenderStage);
        feature.RenderStageSelectors.Add(new Selector { Opaque = opaque, Stage = stage });   // (3)
        feature.PipelineProcessors.Add(new Look { Depth = stage, Opaque = OpaqueRenderStage! });   // (4)
        feature.RenderFeatures.Add(new Dissolving(stage));                 // (5)
    }
}
```

1. Проход; объекты в нём сортируются от ближнего к дальнему — ближние закрывают дальние раньше.
2. Свой шейдер для этого прохода (только глубина, плюс прозрачность листвы и таяние в импостор).
3. Кто попадает в проход — ниже.
4. Поправка состояния видеокарты — ниже.
5. Данные шейдеру при подготовке.

```csharp
private sealed class Selector : RenderStageSelector
{
    public override void Process(RenderObject item)
    {
        if (((1u << (int)item.RenderGroup) & (uint)Opaque.RenderGroup) == 0) return;      // (1)
        if (item is RenderMesh { MaterialPass: { HasTransparency: false } pass }
            && !pass.Parameters.ContainsKey(PgOutlineKeys.PgOutlineWidth)                // (2)
            && GpuAnimationFeature.ResidentOf(item) is not null)                          // (3)
            item.ActiveRenderStages[Stage.Index] = new ActiveRenderStage("StrideForwardShadingEffect.ZPrepass");   // (4)
    }
}
```

1. Объект не попадает в непрозрачные — и в глубину не попадает.
2. Не прозрачный и без контура.
3. Только **осевшие копии** (лес, трава, камни) — они перекрывают себя десятки раз. Персонажи — нет: выигрыша нет, а
   глубина чуть ближе настоящей «съедала» модель (12.12: синяя пони).
4. Включить объекту этот проход со своим шейдером.

```csharp
private sealed class Look : PipelineProcessor
{
    private const int Bias = 8;
    private const float Slope = 1;

    public override void Process(RenderNodeReference reference, ref RenderNode node, RenderObject item, PipelineStateDescription state)
    {
        if (node.RenderStage == Depth)
            (state.RasterizerState.DepthBias, state.RasterizerState.SlopeScaleDepthBias) = (Bias, Slope);      // (1)
        else if (node.RenderStage == Opaque && state.DepthStencilState.DepthBufferFunction == CompareFunction.Less)
            state.DepthStencilState.DepthBufferFunction = CompareFunction.LessEqual;                           // (2)
    }
}
```

1. В проходе глубины глубина пишется **чуть дальше** настоящей (сдвиг): основной проход — другой шейдер, и его точка
   может отличиться в последнем знаке.
2. Основной проход рисует точку, если она **не дальше** записанной (`LessEqual`), а не строго ближе. Без 1 и 2 — рябь:
   часть точек отбрасывалась бы как «закрытая сама собой».

### в) Нарисовать проход перед основным

```csharp
protected override void CollectView(RenderContext context)
{
    base.CollectView(context);
    context.RenderView.RenderStages.Add(stage);                          // этот вид рисует и наш проход
}

protected override void DrawView(RenderContext context, RenderDrawContext drawContext, int eyeIndex, int eyeCount)
{
    if (SceneLook.Now != SceneDraw.Wireframe)                            // в каркасе рёбра не должны прятаться
    {
        using var measured = GpuParts.Measure(drawContext, Part);        // строка «Видеокарта: проход глубины»
        using var restore = drawContext.PushRenderTargetsAndRestore();
        drawContext.CommandList.SetRenderTarget(drawContext.CommandList.DepthStencilBuffer, (Texture?)null);   // только глубина, без цвета
        context.RenderSystem.Draw(drawContext, context.RenderView, stage);
    }
    base.DrawView(context, drawContext, eyeIndex, eyeCount);             // дальше — обычный кадр Stride
}
```

## 5. Свой вид, который можно выключить

Отражения — свой `SceneRenderer` в дереве (`PG.Rendering/Mirrors/SidePass.cs`). Обязательная строка:

```csharp
protected override void CollectCore(RenderContext context)
{
    if (!Enabled) return;          // Stride зовёт сбор и у выключенного: Enabled он смотрит только при рисовании
    ...
    owner.camera.Collect(context);
}
```

Без неё 4 вида отражений собирали и готовили все объекты каждый кадр, даже с выключенными отражениями (глава 13, баг 2).

## Как сделать своё

- **Новый компонент, который рисуется**: класс `IComponentView` в `PG.Rendering/Views` (образец — `WaterView`), строка в
  списке видов `SceneDrawing`, поля — struct в `PG.Game/Components` (глава 2, раздел 6). В `Show` только чтение полей и
  добавление компонентов Stride, ничего не считать каждый кадр.
- **Новый проход над картинкой**: `RenderStage` + `RenderStageSelector` (кто в нём) + свой шейдер; `AddTo(Compositor)` и
  строка в конструкторе `SceneDrawing` в нужном месте порядка (образцы — `DepthPrepass`, `Views/FogRays.cs`).
- **Свой вид**: `SceneRenderer` с `if (!Enabled) return;` в `CollectCore`.

## Проверить

- Тест редактора со снимком: компонент добавлен — на картинке появилось, поле поменяли — поменялось
  (`editor/tests/test_water.py`). Первые секунды кадр чёрный, пока собираются шейдеры: перед снимком `_warm(win)`.
- «Профайлер»: своя строка `GpuParts.Measure`, `views` — не добавился ли лишний вид.
