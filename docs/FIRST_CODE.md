# Твой первый код

Цель: пони сама едет вправо. Нужна одна строка.

1. **Файл → Новый проект**, пустая папка.
2. В панели «Проект»: правая кнопка → **Новый C#-скрипт** → `Mover`.
3. Открой `Scripts/Mover.cs` двойным щелчком. Найди строку с `//` внутри `Update` и убери эти две черты:

   ```csharp
   transform.Position.X += Speed * time.Delta;
   ```

4. **Ctrl+B** — собрать скрипты.
5. Выдели **Pony** → **Добавить компонент** → **Mover**.
6. **F5** — играть. Ещё раз F5 — остановить.

## Что тут написано

| Код | Смысл | В Unity |
|---|---|---|
| `partial struct Mover : IComponent` | компонент | `class Mover : MonoBehaviour` |
| `public float Speed = 2f;` | поле в «Свойствах» | так же |
| `[Range(0, 20)]`, `[Header("…")]`, `[Tooltip("…")]` | ползунок, заголовок, подсказка | так же |
| `void Update(...)` | каждый кадр | `Update()` |
| `ref Transform transform` | буду менять положение | `transform` |
| `in Time time` | только читаю время | `Time.deltaTime` → `time.Delta` |

Что нужно методу, то и пишешь в скобках: `in GameInput input`, `ref Velocity velocity`, `ref Animator animator`.

Отличие от Unity: слово `partial` обязательно, а `Update` сразу обходит всех, кому нужен, на нескольких ядрах.
Повесь `Mover` на сто пони — поедут все сто, и это быстро.

## Попробуй сама

Измени строку и нажми F5. Ответы ниже, но сначала попробуй.

1. Пусть пони едет **вперёд**, а не вправо.
2. Пусть пони **кружится** на месте.
3. Пусть пони **подпрыгивает**.

<details><summary>Ответы</summary>

```csharp
transform.Position += transform.Forward * Speed * time.Delta;   // 1
transform.Turn(90 * time.Delta);                                      // 2
transform.Position.Y = 0.5f + MathF.Abs(MathF.Sin(time.Total * 4));   // 3
```

</details>

## Управлять пони самой

1. Допиши в скобки `in GameInput input`:

   ```csharp
   void Update(ref Transform transform, in Time time, in GameInput input)
   ```

2. Вместо прежней строки:

   ```csharp
   transform.Position.X += input.Move.X * Speed * time.Delta;
   transform.Position.Z -= input.Move.Y * Speed * time.Delta;
   ```

3. **F5**. WASD, стрелки или левый стик геймпада. Раскладка не важна.

`input.Jump.Pressed` — прыжок именно в этом кадре, `input.Jump.Held` — пока держат. Остальное — на
вкладке «Управление».

## Цвет и математика, как в Unity

`Color` и `Mathf` называются и работают так же, как в Unity: код оттуда переносится как есть.

```csharp
public partial struct LightChanger : IComponent
{
    public Color From = Color.white;        // в «Свойствах» — выбор цвета
    public Color To = Color.red;
    public float Speed = 2f;

    void Update(ObjectLink self, in Time time)
    {
        float t = Mathf.PingPong(time.Total * Speed, 1);       // 0 → 1 → 0 → …
        self.MeshRenderer.Material.Color = Color.Lerp(From, To, t);
    }
}
```

- `Color`: `Color.red` и другие, `Color.Lerp`, `Color.Hex("#ff8800")`, `Color.HSVToRGB`, `c.r`, `c.g`, `c.b`, `c.a`.
- `Mathf`: `Lerp`, `InverseLerp`, `Clamp`, `Clamp01`, `SmoothStep`, `SmoothDamp`, `MoveTowards`, `PingPong`, `Repeat`, `DeltaAngle`, `Approximately`, `Sin`, `PI`, `Deg2Rad`…
- `Vector3`: `Vector3.up`, `right`, `forward`, `zero`, `one`; `v.normalized`, `v.magnitude`; `Vector3.Angle`, `SignedAngle`, `MoveTowards`, `ClampMagnitude`, `ProjectOnPlane`, `SmoothDamp`; из .NET — `Lerp`, `Distance`, `Dot`, `Cross`.
- **Вперёд у нас — минус Z**, поэтому `Vector3.forward` = (0, 0, -1). `transform.Forward` с ним согласован.
- `Quaternion`: `Quaternion.Euler(x, y, z)` — тот же поворот, что покажут «Свойства» для этих чисел; `q.eulerAngles`, `AngleAxis`, `LookRotation`, `RotateTowards`, `FromToRotation`, `Angle`, `identity`; из .NET — `Slerp`.
- `Transform`: `Forward`, `Right`, `Up`, `EulerAngles`, `LookAt(точка)`, `Rotate(x, y, z)` вокруг своих осей, `Translate(Vector3.forward * speed * time.Delta)`, `TransformPoint`.
- По кругу, как в Unity: `transform.RotateAround(hero.Position, Vector3.up, 30 * time.Delta)` — 30° в секунду вокруг героя (плюс — по часовой сверху); точка — `Vector3.RotateAround(точка, центр, Vector3.up, угол)`. Стая и обход препятствий — `docs/LOGIC.md`, «Обход по кругу».
- Материал из кода — `docs/SHADERS.md`, «Материал из кода».

## Найти объект и написать в «Консоль»

```csharp
var chest = ObjectLink.Find("Treasure");          // как GameObject.Find; нет — chest.Exists == false
var hero = Tags.Player.Find();                    // по метке
Debug.Log("нашла " + chest.Name);
Debug.LogWarning("осторожно");                    // жёлтым
Debug.LogError("сломалось");                      // красным
```

Поиск идёт по всем объектам: найди один раз (например, когда поле ещё пустое) и запомни, а не ищи каждый кадр.
`chest.Parent` — на ком объект висит.

## Нарисовать подсказку в мире: Debug.DrawLine и Gizmos

```csharp
Debug.DrawLine(transform.Position, target, Color.red);          // отрезок на один кадр
Debug.DrawRay(transform.Position, forward * 5, Color.green, 2f); // луч, виден 2 секунды
Gizmos.color = Color.yellow;
Gizmos.DrawWireSphere(transform.Position, SightRadius);         // радиус обзора
Gizmos.DrawWireCube(center, new Vector3(2, 1, 2));
Gizmos.DrawWireDisc(transform.Position, 3);                     // круг на земле
```

Вызывай в `Update`, пока подсказка нужна. Видно в окне игры и в «Сцене», пока идёт игра. Кнопка гизмо в углу окна
игры прячет их. Обычно подсказки прячутся за предметами. Чтобы видеть сквозь стены — `Gizmos.onTop = true` или
`depthTest: false` у `Debug.DrawLine`. В собранной игре не рисуются и времени не тратят.

Подсказка, которая нужна всё время, — в методе `OnDrawGizmos` компонента: он зовётся каждый кадр отдельно от `Update`.

```csharp
void OnDrawGizmos(in Transform transform)
{
    Gizmos.color = Color.yellow;
    Gizmos.DrawWireSphere(transform.Position, SightRadius);
}
```

Рисуется и в «Сцене» без «Играть». `OnDrawGizmosSelected` — то же, но только у выделенного объекта (или у его детей):

```csharp
void OnDrawGizmosSelected(in Transform transform)
{
    Gizmos.color = Color.red;
    Gizmos.DrawWireSphere(transform.Position, AttackRadius);
}
```

Как это устроено. Если в скриптах проекта есть `OnDrawGizmos`, «Сцена» запускается с кодом игры. После каждой
сборки скриптов процесс «Сцены» сам перезапускается: пара секунд, как после пересборки движка. Причина: список
компонентов движок составляет один раз, при старте. Без `OnDrawGizmos` в скриптах «Сцена» код игры не грузит, и
ничего не меняется. `Update` и остальной код игры в «Сцене» не идут. Код: `engine/link.py` → `use_game_code`.

`Gizmos.color` и `onTop` — свои у каждого потока: системы идут параллельно и цвета друг другу не портят.

## Линия и след: LineRenderer и TrailRenderer

**Линия** — компонент LineRenderer («Добавить компонент» → render) и точки из кода:

```csharp
void Update(ObjectLink self, in Transform transform)
{
    Lines.Set(self, [transform.Position, Target]);      // луч, верёвка, прицел; точек сколько угодно
}
```

`Lines.Clear(self)` — спрятать. Звать можно каждый кадр: список точек переиспользуется, мусора нет.
В «Свойствах»: ширина и цвет начала и конца, прозрачность, Loop (замкнуть), UseWorldSpace (выключено — точки от самого
объекта и ездят с ним), Blend (Additive светится, как лазер), SoftEdges (мягкие края), картинка вдоль линии.

**След** — компонент TrailRenderer, кода не нужно: объект двигается — за ним тянется хвост, который тает за Time секунд.
MinVertexDistance — через сколько метров новая точка. Emitting выключено — новый след не оставляет.

Обе ленты всегда повёрнуты к камере, как в Unity.

## Картинка из кода: Texture2D

```csharp
static Texture2D map;                                   // одна на всех; static — чтобы не создавать каждый кадр

void Update(ObjectLink self, in Time time)
{
    if (map != null) return;
    map = new Texture2D(64, 64);
    map.Fill(Color.black);
    map.SetPixel(10, 20, Color.red);                    // x — слева направо, y — снизу вверх
    map.Apply();                                        // без Apply видеокарта не увидит
    self.MeshRenderer.SetTexture(map);                  // картинка на объекте вместо картинки материала
}
```

Прочитать пиксели файла: `var photo = Texture2D.Load(Photo);` (поле `public TextureLink Photo;`), потом
`photo.GetPixel(x, y)`. Ещё есть `GetPixels`, `SetPixels`, `Fill`. Картинка из файла на объект —
`Renderer.SetTexture(obj, Photo)`. Поменяла пиксели — снова `Apply()`: видеокарте уходит раз в кадр.
Ставить пиксели каждый кадр можно, но большая картинка (1024×1024 и больше) — это миллион точек: меняй только нужные.

## Камера в картинку: RenderTexture

```csharp
static RenderTexture screen;

void Update(ObjectLink self, in Time time)
{
    if (screen != null) return;
    screen = new RenderTexture(256, 256) { Camera = ObjectLink.Find("Security Camera"), FieldOfView = 50 };
    self.MeshRenderer.SetTexture(screen);               // экран охранника, мини-карта, портрет в меню
}
```

Камера смотрит с места объекта `Camera` туда, куда он повёрнут, и рисует каждый кадр. Каждая включённая —
ещё одна отрисовка сцены: держи картинку маленькой, а ненужную выключай `screen.Enabled = false`
(останется последний снимок). Одновременно рисуют до 4. Ещё есть `Near`, `Far`. Выбросить — `screen.Dispose()`.

## Замедлить или остановить игру

`Time.Scale = 0.3f;` — замедление, `Time.Scale = 0;` — мир стоит, `Time.Scale = 1;` — как обычно (как Time.timeScale в Unity).
Действует на `time.Delta`, физику, анимацию, частицы и навигацию; интерфейс, ввод и камера идут по настоящему времени.
Свои таймеры, которые должны идти и на паузе, считай по `time.UnscaledDelta`. Новый запуск игры всегда начинается с 1.

## Если не вышло

Красный текст в «Консоли» называет файл и строку: `Scripts/Mover.cs:22`.

## Какие поля видны в «Свойствах»

`float`, `int`, `bool`, `string`, `Vector3`, свой `enum` и **`ObjectLink`** — ссылка на объект, его перетаскивают мышью:

```csharp
public partial struct Chaser : IComponent
{
    public ObjectLink Target;
    [Range(0, 10)] public float Speed = 4f;

    void Update(ref Transform transform, in Time time)
    {
        if (!Target.Exists) return;
        var way = Target.Position - transform.Position;
        transform.Position += Vector3.Normalize(way) * Speed * time.Delta;
    }
}
```

Прежний вид (`static class` и `[System]`) тоже работает: он удобен, когда правило не принадлежит одному компоненту.
