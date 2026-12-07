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
