# Картинка изнутри

> Незнакомое слово — в [Словаре](../start/WORDS.md). Впервые меняешь движок — сначала [Новое свойство за руку](../start/FIRST_PROPERTY.md).

Рисует `engine/src/PG.Rendering` поверх Stride. Как пользоваться материалами и шейдерами — `SHADERS.md` и
`GRAPHICS.md`; здесь — как это устроено и как добавить своё, не сломав остальное.

## Путь объекта до экрана

1. Редактор шлёт сцену: записи объектов с компонентами (`editor/pg_editor/engine/scene_sync.py`, функция `whole`).
2. `PG.EditorHost/Scene/SceneDrawing.cs` держит список видов: `new MeshView(…)`, `new WaterView(…)`, `new TreesView(…)`…
   Каждый вид (`IComponentView`) отвечает за один компонент: `Component` — его имя в сцене, `Show` — добавить
   объекту Stride то, что его рисует.
3. `SceneView` при каждой правке зовёт `Show` у видов, чьи компоненты есть у объекта, и помнит, что добавил:
   правка компонента убирает старое и ставит новое.
4. Материал — `Materials.Create(MaterialLook)`. `MaterialLook` — record со всем, что видно в материале
   (`Color`, `Style`, `Blend`, `Fur`…). Одинаковый look → тот же материал из кэша.
5. Кроме основного прохода у материала бывают дополнительные: контур (`Outline`) и слои меха — `Materials.ExtrasOf`.
6. Дальность: `ModelBatches.LevelFor` выбирает уровень LOD (`LodSwitch`, пороги — `Assets/LodScreens.cs`),
   `ResidentCulling` + шейдер `PgCulling` отсекают и переключают на импостор (`Impostors/`).

## Новый компонент, который рисуется

Образец — `Views/WaterView.cs` (вода, коммит `6e0e3c4`):

1. Класс в `PG.Rendering/Views`, реализует `IComponentView`. В `Show` — только чтение полей через
   `ComponentReader` и добавление компонентов Stride; ничего не считать каждый кадр.
2. Строка в списке видов `PG.EditorHost/Scene/SceneDrawing.cs`.
3. Поля компонента — struct с `[AddComponentMenu]` в `engine/src/PG.Game/Components/` (вид, значение по умолчанию, подсказка — атрибутами).
4. Тест редактора со снимком: компонент добавлен — на картинке появилось, поле поменяли — картинка поменялась.

## Шейдеры

- Свои шейдеры лежат в `PG.Rendering/Shaders/*.sdsl.txt` и вшиты в сборку (`PG.Rendering.csproj`,
  `EmbeddedResource`). При запуске `ShaderSources.AddBuiltIn` отдаёт их Stride под именем файла.
- **Файл с именем встроенного шейдера Stride заменяет его.** Так сделаны `TransformationSkinning` (импосторы,
  мех), `LightUtil` и другие. Менять такие файлы осторожно: их используют все материалы.
- Шейдеры кодом (`.pgsl`) и Shader Graph собираются в `GraphLook` (`PG.Core/Graphs/ShaderCode.cs`). Ошибка в
  таком шейдере не роняет картинку: материал становится розовым, а текст ошибки — в «Консоль».

### Параметры шейдера из C#

Значение в шейдер передаётся ключом `ParameterKey`. **Класс ключей обязан называться `<ИмяШейдера>Keys`, а поле —
как переменная в шейдере.** Stride связывает их по имени «Шейдер.Переменная», и при другом имени класса
параметр молча не доходит — без ошибки, просто ноль.

```csharp
public static class PgOutlineKeys              // шейдер PgOutline, переменная PgOutlineWidth
{
    public static readonly ValueParameterKey<Vector4> PgOutlineWidth = ParameterKeys.NewValue<Vector4>();
}
pass.Parameters.Set(PgOutlineKeys.PgOutlineWidth, new Vector4(width, 0, 0, 0));
```

Мех ставит параметр в замену `TransformationSkinning`, поэтому его класс — `TransformationSkinningKeys`
(`Fur/FurShells.cs`), хотя лежит в папке меха.

### Смещение вершин

Сдвиг вершин (контур, мех, ветер) делается свойством материала `Displacement = new GraphOffset { Shader = "…" }`.
Шейдер смещения **не наследует** `TransformationSkinning`: тогда он повторяет всю его работу, и объект уезжает
в начало координат. Нужен параметр из `TransformationSkinning` — объяви его там (`cbuffer PerMaterial`) и
читай после `Skinned()`.

## Цвет

Цвета в `MaterialLook`, как и в «Свойствах», — sRGB (как видит глаз). Свет и смешивание считаются в линейном
цвете. Любой цвет из look, который идёт в расчёт не через материал Stride (импосторы, мех, свои буферы),
сначала `ToLinear()` — иначе он выходит бледным.

## Проверка

- Снимок до и после при разных настройках, с одного места камеры. Тесты-образцы: `tests/test_water.py`,
  `tests/test_lod_screens.py`, `tests/test_fur.py`.
- Первые секунды кадр чёрный, пока собираются шейдеры: перед снимком `_warm(win)`.
- FPS — только измеренный, с названием устройства, окно «Профайлер» в редакторе показывает, кто съел время.
