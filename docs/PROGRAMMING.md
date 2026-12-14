# Как у нас программировать

Пошагово, от простого к сложному. Каждый пример — целый файл: положи его
в `Assets/Scripts`, нажми **Ctrl+B**, повесь компонент на объект в «Свойствах»,
**F5**. Все примеры отсюда собирает тест (`editor/tests/test_programming_guide.py`):
если пример перестанет работать с движком, тест это скажет.

Первые шаги с одной строкой — `FIRST_CODE.md`. Здесь — всё остальное.


## 1. Компонент и Update

Компонент — `partial struct` с полями. Поля видны в «Свойствах».
`Update` зовётся каждый кадр для каждого объекта с этим компонентом.

```csharp
public partial struct Spinner : IComponent
{
    [Range(0, 720)]
    public float DegreesPerSecond = 90f;

    void Update(ref Transform transform, in Time time)
    {
        transform.Turn(DegreesPerSecond * time.Delta);
    }
}
```

**Что писать в скобках.** Всё, что нужно методу, — его параметры:

| Параметр | Что даёт |
|---|---|
| `ref Transform transform` | своё место; `ref` — буду менять |
| `in Time time` | время: `time.Delta` — секунды за кадр |
| `in GameInput input` | управление (раздел 2) |
| `ObjectLink self` | «я сам»: имя, удалить себя, чужие компоненты (раздел 3) |
| `ref Animator animator` | любой другой компонент этого же объекта |

`ref` — меняю, `in` — только читаю. Свои поля компонента
(`DegreesPerSecond`) метод может и читать, и менять.

**Чем это отличается от Update в Unity.** Там у каждого объекта свой вызов,
и внутри можно взять что угодно. Здесь движок сам прогоняет `Update` по всем
объектам с компонентом сразу, на нескольких ядрах. Поэтому то, что нужно,
пишут в скобках — так движок знает, кому что можно делать одновременно.
Пользоваться `Update` можно и нужно: сто пони со `Spinner` — это быстро.


## 2. Управление

Действия задаются на вкладке «Управление». По ним редактор сам пишет
`GameInput`: у каждого действия своё поле. Обычные: `Move` и `Jump`.

```csharp
public partial struct Walker : IComponent
{
    public float Speed = 4f;

    void Update(ref Transform transform, in Time time, in GameInput input)
    {
        var move = input.Move;                                  // стик или WASD, от -1 до 1
        transform.Position += new Vector3(move.X, 0, -move.Y) * Speed * time.Delta;
        if (input.Jump.Pressed)                                 // нажали в этом кадре
            Debug.Log("прыжок");
    }
}
```

У кнопки: `Pressed` — нажали в этом кадре, `Held` — держат,
`Released` — отпустили.

**Кнопки как события** — как `PlayerInput` в Unity (Send Messages) или `action.performed += …`: проверять в `Update`
не нужно. Метод с именем `On` + имя действия движок зовёт сам, в тот кадр, когда это случилось:

```csharp
public partial struct Hero : IComponent
{
    void OnJump() => Debug.Log("прыжок");                     // действие сработало (performed)
    void OnInteractStarted(ObjectLink self) { }               // жест начался (started): начали держать E
    void OnInteractCanceled() { }                             // жест сорвался (canceled): отпустили раньше времени
}
```

| Метод | Когда | Как в Unity |
|---|---|---|
| `OnJump()` | действие сработало: нажали, а у «держать» — додержали | `performed` |
| `OnJumpStarted()` | жест начался | `started` |
| `OnJumpCanceled()` | жест закончился или сорвался | `canceled` |

Можно с параметром `ObjectLink self` — сам объект. Нужен `partial` у struct, как для `Update`. Работает для кнопок;
стик (`Move`, `Look`) читают в `Update`: у него значение каждый кадр, а не событие. Набор выключен (`Controls.Use`) —
его кнопки молчат, как и в `Update`.


## 3. «Я сам» и другие объекты

`ObjectLink` — ссылка на объект. Параметр `ObjectLink self` — сам объект.
Поле `public ObjectLink …` — объект, который перетаскивают в «Свойствах».

```csharp
public partial struct Follower : IComponent
{
    public ObjectLink Target;                                   // перетащи сюда объект
    public float Lag = 3f;

    void Update(ref Transform transform, in Time time)
    {
        if (!Target.Exists)
            return;
        transform.Position = Vector3.Lerp(transform.Position, Target.Position, Lag * time.Delta);
    }
}

public partial struct LifeTime : IComponent
{
    public float Seconds = 2f;

    void Update(ObjectLink self, in Time time)
    {
        Seconds -= time.Delta;                                  // своё поле меняется прямо так
        if (Seconds <= 0)
            self.Destroy();
    }
}
```

Найти по имени: `ObjectLink.Find("Door")`. Чужой компонент:
`Target.Has<Health>()`, `Target.Get<Health>()`, `Target.Set(health)`.
Включить или выключить: `Target.SetActive(false)`.


## 4. Касания и зоны

Методы с такими именами движок зовёт сам: `OnTriggerEnter`, `OnTriggerStay`,
`OnTriggerExit` — для зон (`Is Trigger` у Collider), `OnCollisionEnter`,
`OnCollisionStay`, `OnCollisionExit` — для ударов.

```csharp
public partial struct Coin : IComponent
{
    public int Value = 1;

    void OnTriggerEnter(Contact contact, ObjectLink self)
    {
        if (contact.Other.Name != "Pony")
            return;
        Debug.Log($"монета +{Value}");
        self.Destroy();
    }
}
```

`Contact`: `Other` — кто коснулся, `Point` — где, `Normal` — куда смотрит
поверхность, `Speed` — с какой скоростью ударились.


## 5. Префабы: поставить копию

Поле `PrefabLink` — сюда перетаскивают файл `.pgprefab`.

```csharp
public partial struct Shooter : IComponent
{
    public PrefabLink Bullet;
    public float BulletSpeed = 20f;

    void Update(in Transform transform, in GameInput input)
    {
        if (input.Jump.Pressed && Bullet.Exists)
            Bullet.Instantiate(transform.Position + transform.Forward, transform.Rotation, transform.Forward * BulletSpeed);
    }
}
```

Копия появляется в конце кадра; ссылкой, которую вернул `Instantiate`,
можно пользоваться сразу.


## 6. События: что вызвать, выбирают в «Свойствах»

```csharp
public partial struct PressurePlate : IComponent
{
    public GameEvent OnPressed;                                 // в «Свойствах»: ＋ и что вызвать

    void OnTriggerEnter(Contact contact)
    {
        OnPressed.Invoke();
    }
}
```

В «Свойствах» у поля `On Pressed` выбирают объект и метод:
открыть дверь, сыграть Timeline, включить объект. Подробнее — `EVENTS.md`.


## 7. Физика

Скорость тела с RigidBody — компонент `Velocity`. Луч — `Physics.Raycast`.

```csharp
public partial struct Booster : IComponent
{
    public float Push = 8f;

    void Update(ref Velocity velocity, in Transform transform, in GameInput input)
    {
        if (input.Jump.Pressed && Physics.Raycast(transform.Position, -Vector3.UnitY, out RayHit ground, 1.1f))
            velocity.Linear.Y = Push;                           // толкнуть вверх, только стоя на земле
    }
}
```

Ещё: `Physics.SphereCast`, `Physics.OverlapSphere(центр, радиус)`,
`Physics.CheckSphere`. Подробнее — `PHYSICS.md`.


## 8. Звук, частицы, анимация

```csharp
public partial struct Bell : IComponent
{
    public ObjectLink Sparks;                                   // объект с ParticleSystem
    public AudioClipLink Ring;                                  // звук: в «Свойствах» — выбор файла

    void OnCollisionEnter(Contact contact)
    {
        Audio.Play(Ring, contact.Point);                        // один раз, в этом месте
        if (Sparks.Exists)
            Particles.Emit(Sparks, 20, contact.Point);
    }
}

public partial struct PonyMood : IComponent
{
    void Update(ref Animator animator, in GameInput input)
    {
        animator.SetBool("Running", input.Move.Length() > .5f);
        if (input.Jump.Pressed)
            animator.SetTrigger("Jump");
    }
}
```

Музыка: `Audio.PlayMusic(Theme)`, где `public AudioClipLink Theme;`. Файлы проекта — всегда ассетами (`AudioClipLink`,
`SceneLink`, `VideoLink`, `TimelineLink`, `PrefabLink`), не путём строкой. Громкость группы:
`Audio.SetVolume("Music", .5f)`. Подробнее — `SOUND.md`, `ANIMATION.md`, `PARTICLES.md`.


## 9. Интерфейс, сцены, сохранения, Timeline

```csharp
public partial struct ScoreKeeper : IComponent
{
    public int Score;
    public ObjectLink Cutscene;                                 // объект с компонентом Director
    public SceneLink Next;                                      // следующая сцена: в «Свойствах» — выбор файла

    void OnTriggerEnter(Contact contact)
    {
        Score++;
        Ui.SetText("#score", Score.ToString());                 // элемент страницы с id="score"
        Prefs.SetInt("best", Math.Max(Score, Prefs.GetInt("best")));
        if (Score == 10 && Cutscene.Exists)
            Cutscene.Director.Play();
        if (Score == 20)
            Scenes.Load(Next);
    }
}
```

Подробнее — `UI.md`, `SCENES.md`, `TIMELINE.md`.

**Свои файлы** — как `File` в C#, только всегда внутри папки игрока (как `Application.persistentDataPath`):

```cs
Files.WriteAllText("notes/day1.txt", "Нашла ключ");     // папки создаются сами
Files.AppendAllText("log.txt", "ещё строка\n");
string text = Files.ReadAllText("notes/day1.txt");     // нет файла — пустой текст
bool has = Files.Exists("notes/day1.txt");
Files.Delete("log.txt");
string[] names = Files.List("notes");                  // имена файлов в папке
```

Файлы лежат в `Files/` рядом с настройками и сохранениями игрока (`Files.Folder`). Путь наружу (`../`, `/home/…`)
не выполняется: в «Консоли» — предупреждение. Ошибка диска игру не роняет: запись вернёт `false`.

**JSON** — как `JsonUtility` в Unity: вместе с `Files` это свои файлы данных игры.

```cs
public struct Stats { public string Name; public float Health; [SerializeField] private int secret; }

string text = JsonUtility.ToJson(stats, true);           // true — с отступами, удобно читать глазами
Files.WriteAllText("stats.json", text);
var back = JsonUtility.FromJson<Stats>(Files.ReadAllText("stats.json"));
JsonUtility.FromJsonOverwrite("{\"Health\": 50}", ref stats);  // поменять только то, что есть в тексте
```

Как в Unity: пишутся поля `public` и с `[SerializeField]` (и скрытые `[HideInInspector]`), а свойства и `[NonSerialized]` —
нет. Перечисления пишутся именами (`"Mood": "Angry"`), массивы, списки, вложенные структуры, `Vector3`, `Color` — как есть.
Ссылки на объекты сцены (`ObjectLink`) не пишутся. Испорченный текст игру не роняет: `FromJson` вернёт пустое значение,
а «Консоль» скажет, что не так.


## 10. Одно правило на всех: система

Когда правило касается сразу многих разных объектов, пишут не `Update`
внутри компонента, а отдельную систему: статический метод с `[System]`.

```csharp
public partial struct Wind : IComponent
{
    public float Strength = 1f;
}

public static class WindSystem
{
    [System]
    public static void Blow(ref Transform transform, in Wind wind, in Time time)
    {
        transform.Position.X += MathF.Sin(time.Total) * wind.Strength * time.Delta;
    }
}
```

`[System(Order = -10)]` — раньше остальных. Долгая работа на каждом объекте
(путь, зрение) — `[Heavy]` рядом с `[System]`, она поделится между ядрами.


## 11. Несколько ядер

**Сама по себе.** `Update` и системы движок уже делит между ядрами: у каждого объекта
свой вызов, и они идут одновременно. Обычную работу он делит от нескольких тысяч
объектов (раздать лёгкую работу дольше, чем сделать). Тяжёлую — путь, зрение,
выбор цели — пометь `[Heavy]`, и делить начнёт уже с нескольких десятков.

**Правило одно:** каждый объект меняет только себя. Своё место, свои поля, свои
компоненты через `ref`. Чужие объекты в `Update` только читают.

**Свой цикл** — `Jobs.For`: номер от 0 до count, каждый номер пишет только в своё место.

```csharp
public partial struct Hunter : IComponent
{
    public ObjectLink Prey;
    public float Speed = 3f;

    [Heavy]                                                     // считает много: делить между ядрами уже с десятков
    void Update(ref Transform transform, in Time time)
    {
        if (!Prey.Exists)
            return;
        var way = Prey.Position - transform.Position;
        if (way.LengthSquared() > .01f)
            transform.Position += Vector3.Normalize(way) * Speed * time.Delta;
    }
}

public static class Waves
{
    private static readonly float[] heights = new float[4096];  // заводится один раз: в кадре мусора нет

    public static float[] Height(float now)
    {
        Jobs.For(heights.Length, new Wave { Into = heights, Now = now });     // 4096 точек на всех ядрах
        return heights;
    }

    private struct Wave : IJobFor                               // struct: вызов встраивается прямо в цикл
    {
        public float[] Into;
        public float Now;

        public void Execute(int i) => Into[i] = MathF.Sin(Now + i * .1f);
    }
}
```

Короче, но с мусором: `Jobs.For(count, i => result[i] = Think(i));` — так
удобно для пробы, а в кадре лучше `struct` с `IJobFor`. Подробнее — `JOBS.md`.


## 12. Начало и конец: Awake, Start, OnEnable, OnDisable, OnDestroy

Методы с такими именами движок зовёт сам, в скобках — то же, что у `Update`.

```csharp
public partial struct Door : IComponent
{
    public float OpenAngle = 90f;
    public float Closed;

    void Awake(in Transform transform)                          // объект появился: сцена, копия префаба, включили
    {
        Closed = transform.EulerAngles.Y;
    }

    void Start(ObjectLink self)                                 // перед его первым Update
    {
        Debug.Log($"дверь {self.Name} готова");
    }

    void OnEnable() => Debug.Log("включили");                   // и после Awake, и после SetActive(true)
    void OnDisable() => Debug.Log("выключили");                 // SetActive(false) и перед удалением
    void OnDestroy() => Debug.Log("удалили");                   // Destroy, смена сцены, конец игры
}
```

Порядок для новых объектов: всем `Awake`, потом всем `OnEnable`, потом всем `Start` — в начале кадра,
до `Update`. Поэтому в `Awake` уже можно искать другие объекты сцены. `Awake` и `Start` — один раз за жизнь
объекта. Начальные значения по-прежнему удобнее писать прямо у полей.


## 13. Корутины: подождать, не считая время самой

Корутина — метод с `yield return`. Запускает её объект: `self.StartCoroutine(...)`.

```csharp
public partial struct Blinker : IComponent
{
    public float Every = .5f;

    void Start(ObjectLink self)
    {
        self.StartCoroutine(Blink(self, Every));
    }

    static IEnumerator Blink(ObjectLink self, float every)
    {
        bool on = true;
        while (true)
        {
            self.Light.Intensity = on ? 2 : 0;
            on = !on;
            yield return new WaitForSeconds(every);
        }
    }
}
```

| `yield return` | ждёт |
|---|---|
| `null` | следующего кадра |
| `new WaitForSeconds(2)` | 2 секунды игры (`Time.Scale` замедляет) |
| `new WaitForSecondsRealtime(2)` | 2 настоящие секунды |
| `new WaitUntil(() => условие)` / `new WaitWhile(...)` | пока условие станет правдой / перестанет |
| другой метод с `yield` | выполнит его и вернётся |
| корутину, которую вернул `StartCoroutine` | пока она кончится |

Метод корутины — `static`, а объект передают параметром: компонент — `struct`, и `this` внутри корутины был бы
копией. Свои поля из корутины — через `self.Get<Blinker>()` и `self.Set(...)`.

Корутины идут после `Update`, в главном потоке. Объект выключили или удалили — его корутины кончаются.
Остановить самой: `self.StopCoroutine(корутина)`, `self.StopAllCoroutines()`.


## Чего пока нет

Честно, чтобы не искать:

- Нельзя внутри `Update` свободно ходить по всем объектам сцены, как в Unity.
  Для этого — поля `ObjectLink`, `ObjectLink.Find` и события.

Это записано в `plan/ROADMAP.md`.
