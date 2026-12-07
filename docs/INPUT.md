# Управление: как Input System из Unity

Решено 07.12.2026: повторяем идею. Код Unity не копируем: его лицензия это не разрешает.

| В Unity | У нас |
|---|---|
| Input Actions Asset | файл `.pginput` и вкладка «Управление» |
| Action Map | набор действий: Игра, Меню |
| Action + Binding | «Прыжок» = Пробел, кнопка A |
| Composite (WASD) | четыре клавиши дают вектор |
| Processor | мёртвая зона, инверсия |
| Interaction (Hold, Tap) | удержание, двойное нажатие |
| Control Scheme | клавиатура, геймпад, Steam Deck, касания |
| Rebinding | переназначение кнопок в игре |

Устройства: кандидат SDL3, проверить C#-обёртку. Код для неё:

```csharp
[System]
public static void Run(ref Velocity vel, in Player player, in GameInput input)
{
    vel.Value = new Vector3(input.Move.X, 0, input.Move.Y) * player.Speed;
}
```

`GameInput` — struct, который движок создаёт из `.pginput`: опечатку в имени поймает
компилятор. Ввод читается один раз за кадр, поэтому системы в разных потоках видят одно.

Для первой игры: действия, клавиатура и мышь, геймпад, WASD, мёртвая зона.
Потом: удержание, переназначение, касания, гироскоп, VR.
