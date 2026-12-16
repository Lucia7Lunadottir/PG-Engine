# 1. Главный цикл и время

Игра — программа, которая много раз в секунду делает одно и то же: прочитать ввод, шагнуть мир, нарисовать. Один
проход — **кадр**. Ниже — где это у нас в коде, строка за строкой, и как добавить свой шаг.

## 1. Кто зовёт кадр

У нас цикл не крутится сам: движок ждёт просьбу «нарисуй» от редактора (или от окна собранной игры). Каждый кадр
начинается в `PG.EditorHost/HostGame.cs`:

```csharp
private void BeginFrame(ComponentReader request)
{
    frameAsked = Profiler.Start();                          // (1)
    lane = request.Text("view", "scene") == "game" ? 1 : 0; // (2)
    ...
    Resize(request);                                        // (3)
    Prepare(request);                                       // (4)
    long start = Profiler.Start();
    Clock.Step();
    drawing.Update(Camera, GraphicsDevice.Presenter.BackBuffer, Alive, Passed(), Clock.Now);   // (5)
    Profiler.End("culling", start);                         // (6)
    ...
}
```

1. Засечь время: отсюда считается строка профайлера `frame/asked-to-sent` — весь кадр.
2. Чей кадр: окна «Сцена» (0) или «Игра» (1). У каждого своё место в общей памяти.
3. Картинка нужного размера.
4. **`Prepare` — шаг мира.** Он `abstract` в `HostGame`; делает его `PlayGame` — и для «Сцены» (режим редактирования,
   `preview`: мир стоит), и для идущей игры (ниже).
5. Приготовить рисование: LOD, трава, свет, тени, отражения (глава 4).
6. Сколько заняло — строка «Отбор видимого» в профайлере.

Потом Stride сам зовёт `Draw`, а в `EndDraw` картинка уходит в окно (`docs/dev/updates/2-frame.md`).

## 2. Время кадра: `delta`

`PG.EditorHost/Play/PlayGame.cs`, начало `Prepare`:

```csharp
private const float PausedStep = 1f / 60f;
private const float LongestStep = .1f;      // после зависания мир не прыгает далеко вперёд

protected override void Prepare(ComponentReader request)
{
    float delta = Math.Min((float)clock.Elapsed.TotalSeconds, LongestStep), wall = delta;   // (1)
    clock.Restart();                                                                         // (2)
    ...
    if (paused || preview) delta = oneStep ? PausedStep : 0f;                                // (3)
    ...
    bool runs = !preview && (!paused || oneStep) && !splashing;
    float real = delta;
    if (runs) delta *= Time.Scale;                                                           // (4)
```

1. `clock` — секундомер. `delta` = сколько прошло с прошлого кадра, **но не больше 0,1 с**. Почему потолок: кадр завис
   на 2 с (собирался шейдер) — без потолка герой за один шаг пролетит 2 секунды пути, сквозь стену.
2. Секундомер с нуля — к следующему кадру.
3. Пауза или режим редактирования — мир стоит (`0`); кнопка «шаг» — ровно один кадр 1/60 с.
4. Замедление из кода игры: `Time.Scale = 0.3f` → мир идёт втрое медленнее. `real` остаётся настоящим — для меню и
   камеры.

Почему всё движется через `delta`: в коде игры пишут

```csharp
transform.Position += direction * Speed * time.Delta;     // метров в секунду × секунды = метры
```

При 60 кадрах `Delta` ≈ 0,0167, при 30 — 0,033: за секунду проходится одно и то же расстояние, на любом компьютере.
Напишешь `Position += direction * 0.1f` — на быстром компьютере герой побежит вдвое быстрее.

`Time` (`PG.Game/Core/Time.cs`):

```csharp
public struct Time
{
    public float Delta;           // секунд с прошлого кадра (× Scale)
    public float Total;           // секунд с начала игры
    public float UnscaledDelta;   // по настоящим часам: для меню и таймеров на паузе
    public static float Scale { get => scale; set => scale = float.IsFinite(value) ? Math.Clamp(value, 0, 100) : 1; }
}
```

`Scale` защищён: `NaN` или бесконечность из кода игры превращается в 1, а не ломает весь мир.

## 3. Порядок кадра игры

Дальше в `Prepare` — по шагам, в этом порядке:

```csharp
if (runs)
{
    input.Begin();                 // ввод с устройств
    world.Step(delta, real);       // мир игры: код игры, объекты, физика (ниже)
    languages?.Step();             // язык
    nav?.Step(delta);              // навигация
    scenes?.Step();                // переходы сцен
    lands?.Step();                 // земля (лопата в игре)
    timelines?.Step(delta);        // Timeline
    renderer?.Step();              // рисовальщики
}
cameras?.Listen(...);              // камеры
ui?.Step(...);                     // интерфейс
...
animators?.Step(delta);            // анимация и IK
placing!.Run();                    // места объектов → в картинку
instances?.Step();                 // тысячи копий
sound?.Step(...);                  // звук
```

`?.` — «если есть»: в режиме редактирования навигации, звука и физики нет (они создаются только для настоящей игры).

**Порядок важен.** Анимация идёт после мира — потому что код игры в `world.Step` выбирает, какой клип играть. Места
объектов (`placing.Run`) переносятся в картинку после анимации и камер — иначе картинка отставала бы на кадр.

## 4. Шаг мира: `World.Step`

`PG.Game/Core/World.cs`:

```csharp
public void Step(float delta, float unscaled = -1)
{
    Time.Delta = delta;
    Time.UnscaledDelta = unscaled < 0 ? delta : unscaled;
    Time.Total += delta;
    Input.Update(Time.UnscaledDelta);                // (1) ввод
    readInput(Input);
    life.Welcome();                                  // (2) новым объектам: Awake, OnEnable, Start
    for (int i = 0; i < systems.Count; i++)          // (3) все системы — все Update игры
    {
        start = Profiler.Start();
        try
        {
            systems[i].Run();
            Profiler.End(systems[i].Name, start);
        }
        catch (Exception e)                          // (4) упала — убрать её, игра идёт дальше
        {
            var broken = systems[i];
            systems.RemoveAt(i--);
            Failed?.Invoke(broken.Name, e);
        }
    }
    Coroutines.Step(Time.Delta, Time.UnscaledDelta); // (5) корутины
    RunCalls();                                      // (6) события: GameEvent.Invoke, Send, CallLater
    Switch();                                        // (7) SetActive
    SpawnAsked();                                    // (8) Instantiate
    while (later.TryDequeue(out var change)) change();
    DestroyDoomed();                                 //     Destroy
    while (scenes.TryDequeue(out var order)) SceneAsked?.Invoke(order);   // (9) смена сцены
    Physics?.Step(delta);                            // (10) физика
}
```

1. Ввод читается **до** кода игры — чтобы `Update` видел нажатия этого кадра.
2. Объекты, созданные в прошлом кадре, получают `Awake` → `OnEnable` → `Start` **до** своего первого `Update`.
3. Система — это все `Update` одного компонента (их пишет генератор, глава 2). Каждая замеряется: имя системы — строка
   в «Профайлере».
4. `i--` — потому что после `RemoveAt` следующая система сдвинулась на место убранной. Без этого её бы пропустили.
5–9. Всё, что **меняет состав мира**, — после систем. Почему — глава 2: системы идут в нескольких потоках.
10. Физика последней: она видит, куда код игры передвинул объекты в этом кадре.

## 5. Физика: ровными кусками

`PG.Physics/PhysicsWorld.cs`:

```csharp
public const float FixedStep = 1f / 120f;
private const int SubSteps = 2, MaxStepsPerFrame = 12;

public void Step(float delta)
{
    ...
    rest += delta;                                                          // (1)
    int steps = Math.Min((int)(rest / FixedStep), MaxStepsPerFrame);       // (2)
    rest = steps == MaxStepsPerFrame ? 0f : rest - steps * FixedStep;      // (3)
    if (steps == 0) return;
    ReadGame(steps * FixedStep);                                            // (4)
    for (int i = 0; i < steps; i++)
    {
        Native.pg_step(world, FixedStep, SubSteps);                         // (5)
        ReadMoves();
        ReadTouches();
        ReadBroken();
    }
    WriteGame();                                                            // (6)
}
```

1. `rest` — копилка времени: кадры разной длины, а физике нужны ровные шаги.
2. Сколько целых шагов по 1/120 с набралось. Кадр 1/60 — 2 шага; кадр 1/30 — 4.
3. Остаток — к следующему кадру. Но если набралось 12 шагов (компьютер не успевает), копилку **обнуляем**: иначе
   следующий кадр считал бы ещё больше шагов, был бы ещё дольше — и игра «замёрзла» бы навсегда. Лучше замедлиться.
4. Забрать из мира игры, куда код передвинул тела.
5. Шаг Box3D (на C); внутри — ещё 2 подшага для устойчивости.
6. Вернуть в мир игры, куда физика передвинула тела.

## 6. Как добавить свой шаг в кадр

Образец — навигация. Четыре части:

**а) Интерфейс в `PG.Game`** — чтобы код игры мог звать подсистему, не зная, как она сделана
(`PG.Game/Navigation/Nav.cs`):

```csharp
public interface INavigation
{
    bool Ready { get; }
    Vector3? Nearest(Vector3 at, float reach);
    bool Path(Vector3 from, Vector3 to, List<Vector3> into);
}
```

**б) Класс-шаг в `PG.EditorHost/Play`** (`PlayNav.cs`, сокращено):

```csharp
public sealed class PlayNav : IDisposable
{
    private readonly Navigator navigator;
    private bool wanted;

    public PlayNav(World world, SceneView view, string? folder = null)
    {
        world.Navigation = navigator = new Navigator(world);   // подключиться к миру
        wanted = true;                                          // карту построить на первом шаге
    }

    public void Changed() => wanted = true;                     // кто-то сообщил: мир поменялся

    public void Step(float delta)
    {
        if (wanted) { wanted = false; navigator.Build(...); }   // тяжёлое — только когда нужно
        navigator.Step(delta);                                   // лёгкое — каждый кадр
    }

    public void Dispose() => navigator.Dispose();
}
```

**в) Создать при запуске игры** — `PlayGame`, где мир загружается (`world.Load`):

```csharp
nav?.Dispose();
nav = null;
if (!preview)                                   // только в настоящей игре, не в режиме редактирования
    nav = new PlayNav(world, SceneView, Assets.Folder);
```

**г) Строка в `Prepare`** — в нужном месте порядка, с замером:

```csharp
long started = Profiler.Start();
nav?.Step(delta);
Profiler.End("navigation", started);            // строка «Навигация» в «Профайлере»
```

Правила для своего шага:
- читает места объектов — **после** `world.Step`; двигает объекты для картинки — **до** `placing.Run`;
- тяжёлое — не каждый кадр, а по флагу (`wanted`) или в фоне;
- `Dispose` — освободить память при новом запуске игры;
- имя в `Profiler.End` — увидеть его цену в «Профайлере».

## Проверить

- «Профайлер» → своя строка (`navigation`) и `frame/asked-to-sent` до и после.
- Код игры двигается с одинаковой скоростью при 30 и 120 кадрах — значит, везде `* time.Delta`.
