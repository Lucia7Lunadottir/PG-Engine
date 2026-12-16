# 8. Физика

Физический движок каждый шаг: двигает тела (скорость, гравитация) → находит касания (сначала грубо «кто рядом», потом
точно) → решает касания (тела не входят друг в друга, трение, упругость) → сообщает игре, кто с кем столкнулся. У нас
это делает **Box3D** (C, MIT) за нашей прослойкой на C. Ниже — весь путь от C# до Box3D и обратно, по коду.

## 1. Три слоя

```
PG.Physics/PhysicsWorld.cs      C#: тела по объектам, шаг, касания → игре
        │  [LibraryImport]
PG.Physics/Native.cs            C#: объявления функций C и одинаковые с C структуры
        │
engine/native/pg_physics.c      C: прослойка — переводит наши структуры в вызовы Box3D
        │
engine/native/box3d             C: сам Box3D, без изменений
```

Зачем прослойка: Box3D молодой, его API меняется. Все его вызовы — в одном файле на C; C# знает только наши 24 функции
`pg_*`. Поменялся Box3D — правится один `.c`, а не весь движок.

## 2. Как C# зовёт C

`PG.Physics/Native.cs`:

```csharp
internal static unsafe partial class Native
{
    private const string Library = "pgphysics";                     // (1)

    [StructLayout(LayoutKind.Sequential)]                           // (2)
    public struct BodyDesc
    {
        public int Motion, Shape, Sensor, LockRotation, User;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity, Size, Center;
        public float Mass, Friction, Bounce, Gravity;
        public float* Heights;                                      // (3)
        public int CountX, CountZ;
        public ulong Layer, CollidesWith;
        ...
    }

    [LibraryImport(Library)] public static partial ulong pg_body_create(nint world, BodyDesc* desc);   // (4)
    [LibraryImport(Library)] public static partial void pg_step(nint world, float step, int parts);
    ...
}
```

1. Имя собранной библиотеки: `libpgphysics.so` на Linux, `pgphysics.dll` на Windows.
2. **Порядок и размер полей обязаны совпадать** с `struct pg_body_desc` в `pg_physics.c`: C читает байты по смещениям.
   Добавила поле в C# — добавь в то же место в C. Иначе C прочтёт мусор, без ошибки.
3. Указатель: высоты земли не копируются, C читает их прямо из массива C#.
4. `LibraryImport` — .NET сам пишет код вызова функции C при сборке (быстрее старого `DllImport`, работает с NativeAOT).

## 3. Тело: из описания — в Box3D

`engine/native/pg_physics.c`:

```c
PG_API uint64_t pg_body_create( pg_world* w, pg_body_desc* d )
{
    b3BodyDef body = b3DefaultBodyDef();
    body.type = d->motion == 2 ? b3_dynamicBody : d->motion == 1 ? b3_kinematicBody : b3_staticBody;   // (1)
    body.position = pos( d->position );
    body.rotation = quat( d->rotation );
    body.linearVelocity = vec( d->velocity );
    body.gravityScale = d->gravity;
    body.fixedRotation = d->lockRotation != 0;                     // (2)
    body.userData = (void*)(intptr_t)d->user;                      // (3)
    b3BodyId id = b3CreateBody( w->id, &body );

    b3ShapeDef shape = b3DefaultShapeDef();
    float v = volume( d );
    shape.density = v > 1e-6f ? d->mass / v : 1.0f;                // (4)
    shape.baseMaterial.friction = d->friction;
    shape.baseMaterial.restitution = d->bounce;                    // (5)
    shape.isSensor = d->sensor != 0;                               // (6)
    shape.filter.categoryBits = d->layer;                          // (7)
    shape.filter.maskBits = d->collides;
    shape.enableHitEvents = d->motion != 0 && d->sensor == 0;      // (8)

    b3Vec3 c = vec( d->center );
    float hx = 0.5f * d->size[0], hy = 0.5f * d->size[1], hz = 0.5f * d->size[2], r = hx > hz ? hx : hz;
    if ( d->shape == PG_SPHERE )
    {
        b3Sphere sphere = { c, hy > r ? hy : r };
        b3CreateSphereShape( id, &shape, &sphere );
    }
    else if ( d->shape == PG_CAPSULE && hy > r + 0.001f )        // (9)
    {
        float h = hy - r;
        b3Capsule capsule = { { c.x, c.y - h, c.z }, { c.x, c.y + h, c.z }, r };
        b3CreateCapsuleShape( id, &shape, &capsule );
    }
    else if ( d->shape == PG_MESH && d->solid ) add_solid( id, &shape, d );     // (10)
    else if ( d->shape == PG_LAND ) add_land( id, &shape, d );
    else
    {
        b3BoxHull box = b3MakeTransformedBoxHull( hx, hy, hz, at );            // (11)
        b3CreateHullShape( id, &shape, &box.base );
    }
    ...
}
```

1. Вид тела: 0 — статичное (стены, земля — дешевле всего), 1 — кинематическое (двигает код: лифт, герой), 2 —
   динамическое (двигает физика: ящик).
2. Не вращаться — для героев, иначе капсула падает набок.
3. Номер тела в нашем массиве — чтобы по касанию найти объект игры.
4. Box3D хочет **плотность**, а в «Свойствах» — **масса**: плотность = масса / объём формы.
5. Трение и упругость (0 — не отскакивает, 1 — без потерь).
6. Зона (trigger): не сталкивается, только «вошёл/вышел».
7. Слои: `categoryBits` — кто я, `maskBits` — с кем сталкиваюсь. Касание — только если оба согласны.
8. Скорость удара считать только движущимся твёрдым — для `OnCollisionEnter` и звука удара.
9. Капсула — цилиндр с полушариями: две точки и радиус. Если капсула ниже своей ширины — это шар.
10. Сетка модели — только для статичного (вогнутые движущиеся сетки дороги и ненадёжны).
11. По умолчанию — коробка как выпуклая оболочка.

## 4. Шаг

C# (`PhysicsWorld.Step`, глава 1, раздел 5) копит время и шагает ровными кусками по 1/120 с. Каждый кусок:

```c
PG_API void pg_step( pg_world* w, float step, int parts ) { b3World_Step( w->id, step, parts ); }
```

`parts` = 2 подшага внутри: решатель Box3D дважды уточняет касания — стопки ящиков стоят, а не дрожат. После каждого
куска C# забирает, кто куда сдвинулся (`ReadMoves`), кто коснулся (`ReadTouches`), что сломалось (`ReadBroken`).

## 5. Запрос: луч и бросок шара

C# (`PhysicsWorld.cs`):

```csharp
public SweepHit? Sweep(Entity self, Vector3 from, Vector3 way, float radius, ulong layers = ulong.MaxValue)
{
    var hit = Native.pg_sweep(world, IdOf(self), &from, &way, radius, layers);       // (1)
    return hit.Found != 0
        ? new SweepHit(hit.Point, hit.Normal, hit.Fraction, BodyOf(hit.User)?.Entity ?? default)   // (2)
        : null;
}
```

C (`pg_physics.c`):

```c
static float nearest( b3ShapeId shape, b3Pos point, b3Vec3 normal, float fraction, ..., void* context )
{
    pg_query* q = context;
    if ( !solid( shape, q ) ) return -1.0f;                                           // (3)
    q->hit = (pg_hit){ 1, user_of( shape ), { point.x, point.y, point.z }, { normal.x, normal.y, normal.z }, fraction };
    return fraction;                                                                  // (4)
}

PG_API pg_hit pg_sweep( pg_world* w, uint64_t self, const float* from, const float* way, float radius, uint64_t layers )
{
    pg_query q = { 0 };
    q.self = b3LoadBodyId( self );                                                    // (5)
    b3Vec3 zero = { 0, 0, 0 };
    b3ShapeProxy ball = { &zero, 1, radius };
    if ( radius > 0.0f ) b3World_CastShape( w->id, pos( from ), &ball, vec( way ), only( layers ), nearest, &q );   // (6)
    else b3World_CastRay( w->id, pos( from ), vec( way ), only( layers ), nearest, &q );
    return q.hit;
}
```

1. `&from` — адрес переменной: C пишет и читает прямо в неё (поэтому класс `unsafe`).
2. Номер тела → объект игры.
3. Box3D зовёт `nearest` на каждое попадание. Своё тело и зоны пропускаем: `-1` — «не считается, ищи дальше».
4. Вернуть `fraction` (долю пути до попадания) — Box3D дальше ищет **только ближе** этого. В конце в `q.hit` —
   ближайшее.
5. Не замечать себя: луч из героя не должен попасть в героя.
6. Радиус больше 0 — бросок шара (пролезет ли), 0 — луч.

## 6. Касания → методы игры

Box3D отдаёт события касаний после шага → `ContactList` (`PG.Physics/ContactList.cs`): кто, с кем, где, нормаль,
скорость. Генератор (глава 2) пишет системы, которые обходят их и зовут `OnCollisionEnter`, `OnTriggerEnter`…:

```csharp
if (world.Physics is not { } physics) return;
foreach (var e in physics.Contacts(global::PG.ContactKind.Enter))
{
    var self = e.Self;
    if (self.IsNull || !self.HasComponent<...>()) continue;
    ...твой OnCollisionEnter(new Contact(new ObjectLink(e.Other), e.Point, e.Normal, e.Speed))...
}
```

## Как сделать своё

Добавить возможность Box3D (например, новый запрос):

1. Функция в `engine/native/pg_physics.c` с `PG_API`, внутри — вызов Box3D.
2. Объявление в `PG.Physics/Native.cs`: `[LibraryImport(Library)] public static partial … pg_твоё(…);` — типы и
   структуры **точно** как в C.
3. Обёртка в `PhysicsWorld` (C#-типы наружу, указатели внутрь), метод в интерфейсе `IPhysics` для кода игры.
4. Пересобрать натив: `engine/native` (CMake), для Windows — `engine/build-native-windows.sh`.
5. Тест в `engine/tests/PG.Physics.Tests`.

## Проверить

- «Профайлер» — строка «Физика».
- Один и тот же сценарий до и после: бросить ящик, пробежать через дверь, выстрелить лучом.
- Пролетает сквозь стену — меньше `FixedStep` или бросок формы (`Sweep`) для быстрого; дрожат стопки — больше `SubSteps`.
