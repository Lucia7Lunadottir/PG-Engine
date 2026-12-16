# 2. Объекты и компоненты: как движок хранит мир

Мир игры — тысячи объектов. У нас они хранятся как **ECS** (библиотека Friflo.Engine.ECS, исходники в `engine/vendor`):
объект — номер, компонент — `struct` с данными, система — правило «для всех, у кого есть эти компоненты». Почему так:
компоненты одного вида лежат подряд в памяти, цикл по ним идёт без промахов кэша и легко делится по ядрам.

Ниже — путь от твоего `struct` до вызова каждый кадр, по коду.

## 1. Что пишешь ты

```csharp
public partial struct Chaser : IComponent              // (1)
{
    public ObjectLink Target;                           // (2)
    [Range(0, 10)] public float Speed = 4f;             // (3)

    void Update(ref Transform transform, in Time time)  // (4)
    {
        if (!Target.Exists) return;
        var way = Target.Position - transform.Position;
        transform.Position += Vector3.Normalize(way) * Speed * time.Delta;
    }
}
```

1. `IComponent` (`PG.Game/Core/IComponent.cs`) — пометка «это компонент»; внутри это `Friflo.Engine.ECS.IComponent`.
   `partial` — генератор допишет в этот же тип свой метод.
2. `ObjectLink` — ссылка на другой объект (`PG.Game/Core/ObjectLink.cs`): номер сущности + id из сцены.
3. Поле видно в «Свойствах»; атрибут — ползунок от 0 до 10.
4. `ref` — этот компонент **меняю**, `in` — только **читаю**. По этим словам генератор знает, что передать.

## 2. Что из этого пишет генератор

Генератор (`PG.Generators`, генератор исходников Roslyn) запускается **при сборке**, находит такие `struct` и пишет
класс системы. Шаблон — `PG.Generators/SystemModel.cs`, метод `Write`. Для `Chaser` выйдет (имя класса сокращено):

```csharp
internal sealed class System_Chaser_Update : global::PG.ISystem
{
    public string Name => "Chaser.Update";                                       // (1)
    public int Order => 0;                                                        // (2)
    private global::Friflo.Engine.ECS.QueryJob<global::Chaser, global::PG.Transform> job = null!;
    public void Run() => job.RunParallel();                                       // (3)
    public void Start(global::PG.World world)
    {
        job = world.Store.Query<global::Chaser, global::PG.Transform>().ForEach((c0, c1, entities) =>   // (4)
        {
            var s0 = c0.Span;                                                     // (5)
            var s1 = c1.Span;
            for (int i = 0; i < s0.Length; i++) global::Chaser.PgUpdate(ref s0[i], ref s1[i], in world.Time);   // (6)
        });
    }
}
```

1. Имя — строка в «Профайлере» и в «Консоли», если система упадёт.
2. Порядок: `[System(Order = …)]`, меньше — раньше.
3. `RunParallel` — Friflo делит объекты на куски и считает их на нескольких ядрах.
4. **Запрос**: все сущности, у которых есть и `Chaser`, и `Transform`. Friflo держит их сгруппированными (архетипы),
   поэтому это не поиск, а готовые массивы.
5. `Span` — массив компонентов куска подряд в памяти.
6. Вызов твоего `Update` для каждого: `ref s0[i]` — сам компонент по ссылке, без копирования. `PgUpdate` — обёртка,
   которую генератор дописал в твой `partial struct` (поэтому `partial` обязателен).

Как генератор решает, что передать в параметр (`SystemModel.From`):

```csharp
if (p.RefKind != RefKind.Ref && p.RefKind != RefKind.In)                 // без ref/in — ошибка сборки
{
    problems.Add(Diagnostic.Create(Problems.NoRef, p.Locations[0], p.Type.Name));
    return null;
}
var word = p.RefKind == RefKind.Ref ? "ref" : "in";
if (isTime) arguments.Add("in world.Time");                                // Time — общее время мира
else if (isInput) arguments.Add($"in global::PG.InputValue<{...}>.Current");   // управление
else
{
    arguments.Add($"{word} s{components.Count}[i]");                       // компонент — из запроса
    components.Add(full_);
}
```

Ошибки генератора (`PG.Generators/Problems.cs`) — это ошибки **сборки** в «Консоли» с файлом и строкой, а не падение
игры. Компонентов в одной системе — не больше 5 (`MaxComponents`).

Методы с особыми именами генератор зовёт не каждый кадр, а по событию (`SystemModel.Calls`):

```csharp
["OnTriggerEnter"] = "Enter, true", ["OnCollisionEnter"] = "Enter, false", ...   // касания из физики
["OnAnimationEvent"] = Animation,
["Awake"] = Life, ["OnEnable"] = Life, ["Start"] = Life, ["OnDisable"] = Life, ["OnDestroy"] = Life,
```

Для касаний он пишет не запрос, а обход списка касаний физики:

```csharp
if (world.Physics is not { } physics) return;
foreach (var e in physics.Contacts(global::PG.ContactKind.Enter))
{
    var self = e.Self;
    if (self.IsNull || !self.HasComponent<...>()) continue;
    ...вызов OnCollisionEnter...
}
```

## 3. Жизнь объекта: Awake, OnEnable, Start

`PG.Game/Core/Life.cs`, `Welcome` — в начале каждого `World.Step`, до систем:

```csharp
public void Welcome()
{
    foreach (var (entity, part) in added.ToArray())            // (1) компонент добавили к живому объекту
    {
        if (entity.IsNull || born.Contains(entity)) continue;
        For = part;                                             //     только этому компоненту
        Run(LifeKind.Awake, [entity]);
        if (entity.Enabled) Run(LifeKind.OnEnable, [entity]);
        Run(LifeKind.Start, [entity]);
        For = null;
    }
    added.Clear();
    if (born.Count == 0) return;
    batch.Clear();
    foreach (var entity in born)                                // (2) новые объекты — все разом
        if (!entity.IsNull) batch.Add(entity);
    born.Clear();
    Run(LifeKind.Awake, batch);                                 // (3) сначала Awake у всех
    Run(LifeKind.OnEnable, batch.Where(e => !e.IsNull && e.Enabled).ToList());
    Run(LifeKind.Start, batch.Where(e => !e.IsNull).ToList());  // (4) потом Start у всех
}
```

1. `ObjectLink.Add` на живом объекте — `Awake`/`Start` получает **только новый компонент**, а не весь объект заново.
2. Объекты, появившиеся за прошлый кадр.
3–4. Сначала `Awake` у **всех** новых, потом `Start` у всех: поэтому в `Start` уже можно найти любой объект — все
   прошли `Awake`.

## 4. Почему создание и удаление — в конце кадра

Системы идут в нескольких потоках (`RunParallel`). Если бы `Destroy` удалял сразу, другой поток в этот момент мог бы
читать этот же массив. Поэтому всё, что меняет состав мира, **кладётся в очередь** и выполняется после систем, в одном
потоке. `PG.Game/Core/World.cs`:

```csharp
private readonly ConcurrentQueue<Entity> doomed = new();      // системы работают в нескольких потоках
public void Destroy(Entity entity) => doomed.Enqueue(entity); // убрать — в конце кадра

private readonly ConcurrentQueue<Action> later = new();
public void Later(Action change) => later.Enqueue(change);    // добавить/убрать компонент — в конце кадра

public void Spawn(SpawnOrder order) => spawns.Enqueue(order); // Instantiate — в конце кадра
```

`ConcurrentQueue` — очередь, в которую безопасно класть из многих потоков сразу. В `World.Step` после систем:

```csharp
SpawnAsked();
while (later.TryDequeue(out var change)) change();
DestroyDoomed();
```

Поэтому объект после `Destroy` исчезает «не сразу», а добавленный компонент появляется в следующем кадре. Так задумано.

### Образец своего кода в том же стиле

`PG.Game/Cameras/CameraImpulse.cs` — толчок камеры. Код игры зовёт `CameraImpulse.At(place, 1f)` из любой системы, в
любом потоке:

```csharp
private static readonly ConcurrentQueue<Wave> Fresh = new();   // (1) сюда кладут из систем
private static readonly List<Wave> Waves = [];                  // (2) здесь живут — читает один поток

public static void At(Vector3 place, float force, float radius = 30, float time = .5f)
{
    if (force > 0 && radius > 0 && time > 0) Fresh.Enqueue(new Wave(place, force, radius, time));   // (3)
}

internal static (Vector3 Shift, Quaternion Turn) Feel(Vector3 eye, float delta)    // (4) зовут камеры, один поток
{
    while (Fresh.TryDequeue(out var wave)) Waves.Add(wave);    // (5)
    float power = 0, time = 0;
    for (int i = Waves.Count - 1; i >= 0; i--)                  // (6)
    {
        var w = Waves[i];
        w.Age += delta;
        if (w.Age >= w.Time)
        {
            Waves.RemoveAt(i);
            continue;
        }
        float near = Math.Clamp(1 - Vector3.Distance(eye, w.Place) / w.Radius, 0, 1), fade = 1 - w.Age / w.Time;
        power += w.Force * near * fade * fade;                  // (7)
        time = Math.Max(time, w.Age);
    }
    ...
}
```

1–2. Две коллекции: потокобезопасная — «положить», обычная — «жить».
3. Проверка входа: нулевой силы или времени не бывает.
4. `internal` — код игры этого не видит, зовёт только движок.
5. Перенос из очереди в список — в одном потоке.
6. Обход **с конца**: `RemoveAt(i)` сдвигает только уже пройденное.
7. Сила: дальше от взрыва — слабее (`near` от 1 до 0), к концу — слабее (`fade²` — гаснет плавно, а не обрывается).

## 5. Пул копий

`PG.Game/Core/PrefabCopies.cs`: убранная копия префаба не удаляется, а ждёт следующего `Instantiate`:

```csharp
internal string Take(string prefab)
{
    if (waiting.TryGetValue(prefab, out var queue) && queue.TryDequeue(out var ready)) return ready;   // есть спящая — её
    var id = Guid.NewGuid().ToString("N")[..12];                                                       // нет — новая
    ...
}
```

Поэтому стрельба не создаёт мусора в памяти и пауз на его сборку.

## 6. Компонент движка для всех игр

Компоненты, которые нужны всем играм, — `engine/src/PG.Game/Components/`. Пример — `Water.cs`:

```csharp
[AddComponentMenu("render")]              // раздел в меню «Добавить компонент»
public struct Water
{
    [Default("#3fc2c9")]                  // значение у нового компонента
    [Tooltip("цвет на мелководье")]       // подсказка в «Свойствах»
    public Color Shallow;

    [Default(3f)]
    [Min(0.05f)]
    [Max(100f)]                           // ползунок от 0,05 до 100
    [Tooltip("на сколько метров видно дно")]
    public float Clarity;
    ...
}
```

Это **только описание полей** для «Свойств»: рисует воду вид `PG.Rendering/Views/WaterView.cs`, который читает
компонент из сцены по именам полей (глава 4, «Новый компонент, который рисуется»). Полный урок — `docs/ENGINE.md`,
«Урок 2».

## Проверить

- «Профайлер» — строка системы по её `Name` (`Chaser.Update`) и «Объекты» (создание и удаление).
- Ошибка генератора — ошибка сборки в «Консоли». Тесты генератора — `engine/tests/PG.Game.Tests/GeneratorTests.cs`.
- «Мусор за кадр» внизу профайлера у пулов — около 0.
