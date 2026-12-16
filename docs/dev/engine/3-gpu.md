# 3. Как видеокарта рисует — на нашем коде

Модель — треугольники. Треугольник — три **вершины**. Видеокарта берёт вершины, **шейдер вершин** ставит каждую на
экран, видеокарта закрашивает точки внутри треугольника, **шейдер точек** даёт каждой цвет, **буфер глубины**
оставляет только ближнее. Процессор только говорит «нарисуй это» — **вызов отрисовки**.

Ниже — всё это на коде земли, пачек и шейдеров движка.

## 1. Вершина и буферы: кусок земли

`PG.Rendering/Views/TerrainChunk.cs` — один квадрат земли 64 × 64 клетки.

### Вершина

```csharp
public const int Cells = 64, Levels = 6;
private const int Row = Cells + 1;                      // 65 точек в ряду на 64 клетки

[StructLayout(LayoutKind.Sequential)]                   // (1)
private struct Vertex { public Vector3 Position, Normal; public Color Low, High; }      // (2)

private static readonly VertexDeclaration Layout = new(                                 // (3)
    VertexElement.Position<Vector3>(), VertexElement.Normal<Vector3>(),
    VertexElement.Color<Color>(0), VertexElement.Color<Color>(1));
```

1. `Sequential` — поля лежат в памяти ровно в этом порядке: видеокарта читает байты, а не C#-объект.
2. Что знает вершина: место, нормаль (куда смотрит склон — для света) и **доли восьми слоёв краски** — четыре в `Low`,
   четыре в `High` (по байту на слой). Шейдер точек смешивает текстуры травы, камня, песка по этим долям.
3. `VertexDeclaration` — описание для видеокарты: «в каждой вершине место, нормаль, два цвета». Без него байты
   непонятны.

### Буфер вершин и буфер индексов

```csharp
public void Upload(GraphicsDevice device, Buffer indices)
{
    buffer?.Dispose();                                                   // (1)
    buffer = Buffer.Vertex.New(device, vertices);                        // (2)
    var box = Box();
    Mesh = new Mesh
    {
        Draw = new MeshDraw
        {
            PrimitiveType = PrimitiveType.TriangleList,                  // (3)
            VertexBuffers = [new VertexBufferBinding(buffer, Layout, vertices.Length)],
            IndexBuffer = new IndexBufferBinding(indices, false, Triangles.Length),      // (4)
            StartLocation = Ranges[0].Start, DrawCount = Ranges[0].Count,                // (5)
        },
        BoundingBox = box, BoundingSphere = BoundingSphere.FromBox(box),                 // (6)
    };
}
```

1. Старый буфер — освободить сразу: память видеокарты не собирает сборщик мусора.
2. Массив вершин копируется в память видеокарты.
3. Каждые три индекса — треугольник.
4. **Буфер индексов один на все куски земли** (`TerrainChunk.Indices`, `ushort` — 2 байта на номер): сетка у всех
   кусков одинаковая, разные только высоты в вершинах.
5. С какого индекса и сколько рисовать. Здесь — **уровень подробности**: все 6 уровней лежат в одном буфере подряд, а
   уровень выбирается диапазоном:

```csharp
public void Choose(Vector3 eye, float pixels, float step)
{
    float scale = Scale(eye, pixels);                     // сколько точек экрана на метр у ближнего края куска
    int level = Levels - 1;
    while (level > 0 && !Fine(level, scale, step)) level--;     // самый простой уровень, который ещё «хорош»
    (Mesh.Draw.StartLocation, Mesh.Draw.DrawCount) = Ranges[level];
}

private bool Fine(int level, float scale, float step) =>
    errors[level] * scale <= 1.5f                         // ошибка формы — не больше 1,5 точки экрана
    && step * stride * (1 << level) * scale <= 14f;       // клетка — не крупнее 14 точек (краска не расплывается)
```

   Сменить подробность — поменять два числа. Ни новой сетки, ни копирования.

6. Коробка куска — для отсечения: вне взгляда — не рисуется.

Тень земли — **вторая сетка на тех же буферах** со своим диапазоном (`TerrainChunk.Shadow`, ошибка до 6 точек) — глава 6.

## 2. Пачка: одна модель — тысяча копий одним вызовом

`PG.Rendering/Animation/ModelBatch.cs`. Что видеокарта знает об одной копии:

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct InstanceData
{
    public Vector4 X, Y, Z;             // (1) место в мире
    public Vector4 Frames, Mix;         // (2) четыре кадра анимации с долями и их веса
    public Vector4 Shapes, Weights;     // (3) мимика: номера и силы
}
```

1. Матрица места — тремя строками (четвёртая у всех `0 0 0 1`, её не шлют).
2. Анимация: какие кадры смешать (глава 9).
3. Мимика.

Это 7 × 16 = 112 байт на копию. Массив `InstanceData` всех копий лежит в буфере видеокарты, а вызов один: «нарисуй эту
модель N раз». Шейдер вершин берёт **номер копии** и читает её строки.

## 3. Шейдер вершин: ставим вершину на место

`PG.Rendering/Shaders/TransformationSkinning.sdsl.txt` — замена встроенного шейдера Stride (файл с тем же именем
заменяет его, `docs/GRAPHICS.md`). Чтение места копии:

```hlsl
rgroup PerDraw.PgAnimation
{
    stage StructuredBuffer<Row> PgPoses;        // кадр за кадром, в кадре по три строки матрицы на кость
    stage StructuredBuffer<Row> PgInstances;    // по 7 строк на копию, см. InstanceData
    stage StructuredBuffer<Row> PgShapes;       // мимика
}
```

`StructuredBuffer` — массив в памяти видеокарты, который шейдер читает по номеру. Импостор (дальнее дерево картинкой)
ставится так:

```hlsl
void Impostor()
{
    float4 x = Own(0);                       // (1) строки места этой копии
    float4 y = Own(1);
    float4 z = Own(2);
    float4 c = float4(streams.Position.xyz, 1);
    float3 center = float3(dot(x, c), dot(y, c), dot(z, c));                         // (2)
    float scale = sqrt(max(dot(x.xyz, x.xyz), max(dot(y.xyz, y.xyz), dot(z.xyz, z.xyz))));
    float3 toEye = Projection._44 > 0.5f                                              // (3)
        ? normalize(mul(float4(0, 0, 1, 0), ViewInverse).xyz)
        : normalize(Eye.xyz - center);
    float3 side = cross(float3(0, 1, 0), toEye);                                      // (4)
    float3 right = dot(side, side) > 1e-8f ? normalize(side) : float3(1, 0, 0);
    float3 up = cross(toEye, right);
    float2 corner = streams.meshNormal.xy;                                            // (5)
    ...
    streams.PositionWS = float4(center + (right * corner.x + up * corner.y) * PgResident.w * scale, 1);   // (6)
}
```

1. `Own(n)` — n-я строка `InstanceData` этой копии.
2. Место в мире = матрица × точка. `dot(x, c)` — строка матрицы на вектор.
3. Куда смотреть квадрату. `Projection._44` — угловой элемент матрицы проекции: 1 у проекции **без перспективы** (так
   рисует тень солнце: лучи параллельны), 0 у обычной камеры. В тени — лицом вдоль солнца (`ViewInverse` — где камера
   тени и куда смотрит), иначе — лицом к глазу. До 17.12 было только «к глазу» — в тени квадрат смотрел мимо солнца, и
   тень дерева выходила косой.
4. Право и верх квадрата: векторное произведение с «вверх». Если смотрим ровно сверху, «право» не определено —
   берём ось X.
5. Четыре вершины квадрата лежат в одной точке, а угол (−1…1) записан в нормаль — так модель квадрата одна на всех.
6. Вершина = центр + угол × размер. Дальше Stride умножит на вид и проекцию — точка на экране.

## 4. Отбор на видеокарте: вычислительный шейдер

Решать «какие из 10 000 деревьев видны и каким уровнем» на процессоре — 10 000 проверок каждый кадр. Мы считаем это на
видеокарте: `PG.Rendering/Shaders/PgCulling.sdsl.txt`, по потоку на копию.

```hlsl
float4 x = All[i * 7].V;                                   // (1) место копии i
float4 y = All[i * 7 + 1].V;
float4 z = All[i * 7 + 2].V;
float4 middle = float4(Shape.xyz, 1);
float3 at = float3(dot(x, middle), dot(y, middle), dot(z, middle));      // (2) центр в мире
float size = Shape.w * sqrt(max(dot(a, a), max(dot(b, b), dot(c, c))));  // (3) радиус с масштабом
if (distance(at, Eye.xyz) - size > Veil.x || OutsideView(at, size))      // (4)
    return;
if (Mode.w > 0.5f && Hidden(at, size))                                   // (5)
    return;
float part = size / max(0.01f, depth * Eye.w);                           // (6)
if (part < Mode.y)                                                        // (7)
    return;
... выбрать уровень ...
Put(level, i);                                                            // (8)
```

1. Каждый поток видеокарты берёт свою копию `i` (7 строк на копию — те же `InstanceData`).
2. Центр модели в мире.
3. Радиус с учётом масштаба копии.
4. Дальше тумана (`Veil.x`) или вне пирамиды взгляда — не рисовать.
5. Закрыта стенами (пирамида глубины прошлого кадра, только камера игры).
6. **Доля экрана**: радиус / (расстояние × тангенс угла). Не метры — поэтому одинаково на 4K и Steam Deck.
7. Слишком мелкая (в тени — мельче 5 %) — не рисовать.
8. Записать номер в список своего уровня:

```hlsl
void Put(int level, uint value)
{
    ...
    InterlockedAdd(Orders[((uint)level * parts + n) * 5 + 1], 1, before);   // (1)
    ...
    Visible[(uint)level * (uint)(Rules.z + 0.5f) + place] = value;           // (2)
}
```

1. `InterlockedAdd` — тысячи потоков одновременно добавляют «+1» к счётчику уровня, не мешая друг другу; `before` — каким
   был счётчик: это и есть место этой копии в списке. Сам счётчик — число копий в **непрямом вызове** (indirect draw):
   видеокарта рисует столько, сколько насчитала, процессор это число даже не узнаёт.
2. Номер копии — в список видимых.

Отсюда ловушка: у пачек профайлер показывает 0 треугольников — их число знает только видеокарта.

## 5. Где упор: процессор или видеокарта

| Упор | В профайлере | Что помогает |
|---|---|---|
| процессор | «Рисование: процессор» большое; много объектов в `views` | меньше вызовов (пачки), меньше видов, не готовить невидимое |
| видеокарта | «Видеокарта: …» большое | меньше треугольников вдали, дешевле шейдер точек, меньше разрешение, тени реже |

## Как сделать своё

- **Своя сетка** (как земля): массив вершин со своим `struct Vertex` + `VertexDeclaration`, `Buffer.Vertex.New`,
  `MeshDraw`; уровни подробности — диапазонами одного буфера индексов.
- **Много одинаковых** — через пачки: `ModelBatches.Create` (глава 6), не по `ModelComponent` на копию.
- **Своё в шейдере вершин** — новый метод в `TransformationSkinning` по образцу `Impostor()`; параметр из C# — ключ
  `TransformationSkinningKeys` (`docs/GRAPHICS.md`, «Ключи в C#»).

## Проверить

- Вызовы и треугольники внизу «Профайлера» до и после — от нагрузки не зависят.
- «Видеокарта: …» по частям, `views` — сколько видов и объектов.
