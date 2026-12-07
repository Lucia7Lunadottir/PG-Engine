# Твой первый код

Цель: пони сама едет вправо. Нужна одна строка.

1. **Файл → Новый проект**, пустая папка.
2. В панели «Проект»: правая кнопка → **Новый C#-скрипт** → `Mover`.
3. Открой `Scripts/Mover.cs` двойным щелчком. Найди «Твой код» и напиши под ним:

   ```csharp
   transform.Position.X += mover.Speed * time.Delta;
   ```

4. **Ctrl+B** — собрать скрипты.
5. Выдели **Pony** → **Добавить компонент** → **Mover**.
6. **F5** — играть. Ещё раз F5 — остановить.

## Что тут написано

| Код | Смысл | В Unity |
|---|---|---|
| `struct Mover : IComponent` | данные: скорость | поля в MonoBehaviour |
| `[System]` | вызывать каждый кадр | `Update()` |
| `ref Transform transform` | буду менять положение | `transform` |
| `in Mover mover` | только читаю скорость | `this` |
| `time.Delta` | секунд с прошлого кадра | `Time.deltaTime` |

Главное отличие от Unity: система одна на всех. Повесь `Mover` на сто пони — поедут все сто.

## Попробуй сама

Измени строку и нажми F5. Ответы ниже, но сначала попробуй.

1. Пусть пони едет **вперёд**, а не вправо.
2. Пусть пони **кружится** на месте.
3. Пусть пони **подпрыгивает**.

<details><summary>Ответы</summary>

```csharp
transform.Position += transform.Forward * mover.Speed * time.Delta;   // 1
transform.Turn(90 * time.Delta);                                      // 2
transform.Position.Y = 0.5f + MathF.Abs(MathF.Sin(time.Total * 4));   // 3
```

</details>

## Управлять пони самой

1. Допиши в скобки `in GameInput input`:

   ```csharp
   public static void Run(ref Transform transform, in Mover mover, in Time time, in GameInput input)
   ```

2. Вместо прежней строки:

   ```csharp
   transform.Position.X += input.Move.X * mover.Speed * time.Delta;
   transform.Position.Z -= input.Move.Y * mover.Speed * time.Delta;
   ```

3. **F5**. WASD, стрелки или левый стик геймпада. Раскладка не важна.

`input.Jump.Pressed` — прыжок именно в этом кадре, `input.Jump.Held` — пока держат. Остальное — на
вкладке «Управление».

## Если не вышло

Красный текст в «Консоли» называет файл и строку: `Scripts/Mover.cs:22`.
