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

## Геймпады — главное (её слова 07.12.2026)

«Работает на любом геймпаде и нормально определяет Xbox и PlayStation».

Берём **SDL3**: он приводит все геймпады к одной раскладке и различает Xbox 360 / One, PS3 / PS4 /
PS5 и Switch (https://wiki.libsdl.org/SDL3/SDL_GamepadType). В системе уже есть.

- Действие пишется по месту кнопки («нижняя»), а подсказка сама показывает A или ✕.
- Подключили другой геймпад во время игры — подсказки меняются на лету.
- Дешёвые геймпады притворяются чужими: игрок может сам выбрать вид подсказок.
- Не проверено: C#-обёртка, Steam Deck, Steam Input (он может выдавать любой геймпад за Xbox).

## Пример целиком: персонаж и меню паузы

Персонаж ходит стиком или WASD, поворачивается мышью, прыгает, открывает сундук, **удерживая** E, и ставит игру на паузу.
В паузе работает только меню: Escape возвращает в игру, кнопка в меню переназначает прыжок.

**1. Вкладка «Управление».** Два набора действий: `Game` и `Menu`.

| Набор | Действие | Чем вызывать | «Нажать» |
|---|---|---|---|
| `Game` | `Move` | WASD и левый стик | — |
| `Game` | `Look` | мышь (Delta) и правый стик | — |
| `Game` | `Jump` | Пробел, нижняя кнопка геймпада | обычное |
| `Game` | `Interact` | E, левая кнопка геймпада | **Удержание**, 0,5 с |
| `Game` | `Pause` | Escape, Start | обычное |
| `Menu` | `Back` | Escape, правая кнопка геймпада | обычное |

Сохранила — редактор сам написал `GameInput` (у каждого действия своё поле) и `InputMaps` (имена наборов).

**2. Скрипт `Scripts/Hero.cs`.** `using` писать не нужно: `PG` и `System.Numerics` подключены сами.

<!-- input-example -->
```csharp
public partial struct Hero : IComponent
{
    public float Speed = 4f;
    public float TurnSpeed = 90f;
    public int Opened;

    public Hero() { }

    // Каждый кадр — то, что меняется плавно: стик, мышь и круг «держи E»
    void Update(ref Transform transform, in Time time, in GameInput input)
    {
        Vector2 move = input.Move;                                  // от -1 до 1; WASD и стик — одно и то же
        transform.Position += new Vector3(move.X, 0, -move.Y) * Speed * time.Delta;
        transform.Rotate(0, input.Look.X * TurnSpeed * time.Delta, 0);
        Ui.SetProgress("#hold", input.Interact.Progress);           // 0…1, пока держат E
    }

    // Кнопки — событиями: движок зовёт сам, в тот кадр, когда это случилось
    void OnJump()
    {
        Debug.Log("прыжок");
        Controls.Rumble(.3f, .1f, .15f);                             // геймпад дрогнул; на клавиатуре — ничего
    }

    void OnInteractStarted() => Ui.Show("#hold", true);             // начали держать — показать круг

    void OnInteract(ObjectLink self)                                  // додержали полсекунды
    {
        Opened++;
        Ui.SetText("#hint", $"Открыто сундуков: {Opened}");
    }

    void OnInteractCanceled() => Ui.Show("#hold", false);           // отпустили — раньше или после, круг прячем

    void OnPause()
    {
        Controls.Use(InputMaps.Menu);                                // теперь работает только набор Menu
        Ui.Show("#pause", true);
        Ui.SetText("#jump-key", $"Прыжок: {Controls.Label("Jump")}");  // «Space», «A» или «✕» — по устройству
    }
}

public partial struct PauseMenu : IComponent
{
    void OnBack()
    {
        Controls.Use(InputMaps.Game);                                // назад в игру
        Ui.Show("#pause", false);
    }

    // Для кнопок меню: у кнопки «＋ Что вызвать» → объект с PauseMenu → метод
    public void RebindJump() => Controls.Rebind("Jump");            // ждёт новую кнопку; Escape отменяет
    public void DefaultKeys() => Controls.ResetBindings();
}
```

**3. Сцена.** `Hero` — персонажу, `PauseMenu` — любому объекту (например, тому, где страница интерфейса с `#pause`).

Что здесь важно:

- **Стик и мышь — в `Update`**: у них значение каждый кадр. **Кнопки — методами `On…`**: `OnJump()` — сработало,
  `OnJumpStarted()` — начали, `OnJumpCanceled()` — жест закончился. Как `performed`, `started`, `canceled` в Unity:
  `Canceled` приходит и после удачного удержания, когда кнопку отпустили.
- Кнопку можно проверить и в `Update`: `if (input.Jump.Pressed)` — нажали в этом кадре, `Held` — держат,
  `Released` — отпустили. Это удобно, когда кнопка влияет на движение («бег, пока держат Shift»).
- **Выключенный набор молчит**: в паузе `OnJump` не придёт, сколько ни жми Пробел.
- Опечатку в имени действия (`input.Jmup`) поймает компилятор: `GameInput` пишет редактор по вкладке.
- Ввод читается один раз за кадр: все системы, даже в разных потоках, видят одно и то же.
- В «Логике» то же самое — узел `OnButton` (`When`: Pressed, Released, Held).

## Что сделано (07.12.2026)

- Вкладка «Управление», файл `Input.pginput` в папке проекта, новый проект получает готовый набор.
- По нему редактор пишет `.pg/GameInput.g.cs`: отсюда подсказки в UniPy Studio.
- Геймпады: SDL3 (`PG.Devices`). Xbox, PlayStation, Nintendo проверены на **виртуальных** устройствах с
  настоящими кодами, а её настоящий DualSense определился сам. Подключение и отключение на ходу, играет
  последний использованный.
- **Раскладка не важна** (её требование: не как в Unreal). Клавиши узнаются по месту: в игре —
  `widgets/keys.py`, горячие клавиши редактора — `app/layout_keys.py`. Отдельная игра (1.9) должна брать
  scancode из SDL, а не букву.

## Как пользоваться

**Вкладка «Управление».** Слева сверху — набор действий (Action Map), под ним сами действия, справа — чем их вызывать.

| Что нужно | Как |
|---|---|
| второй набор, например для меню | «＋» возле набора. С начала игры включён только первый |
| держать, коснуться, нажать дважды | список «Нажать» возле имени действия |
| Shift + E | ⚙ в строке назначения → «Вместе с» |
| чувствительность, мёртвая зона, Y наоборот | там же, ⚙ |
| увидеть, что нажато в игре | кнопка 🎮 в окне «Игра» |

Сочетания с Ctrl внутри редактора достаются редактору: проверяй на Shift или Alt.

## В коде

```csharp
public partial struct Door : IComponent
{
    void Update(in GameInput input)
    {
        if (input.Interact.Performed) { }           // жест удался: нажали или додержали
        float circle = input.Interact.Progress;     // 0…1, для кружка «держи E»
        if (input.Pause.Performed) Controls.Use(InputMaps.Menu);
    }
}
```

`Pressed` и `Released` — сама кнопка, `Started`, `Performed`, `Canceled` — жест, как в Unity.

**Или событиями, без Update:** `void OnInteract()` — сработало, `OnInteractStarted()` — начали, `OnInteractCanceled()` —
сорвалось (как `performed`, `started`, `canceled`). Подробно — `PROGRAMMING.md`, раздел 2. В «Логике» — узел `OnButton`.

| Команда | Что делает |
|---|---|
| `Controls.Use("Menu")` | включить только этот набор |
| `Controls.Enable("Menu", false)` | выключить набор, не трогая другие |
| `Controls.Rebind("Jump")` | ждать от игрока новую кнопку; Escape отменяет |
| `Controls.Rebind("Move", "up")` | то же для одной из четырёх клавиш |
| `Controls.ResetBindings()` | вернуть кнопки, как задумано |
| `Controls.Label("Jump")` | подпись: «Space», «A» или «✕» |
| `Controls.Rumble(.8f, .2f, .3f)` | вибрация |

Кнопки, которые игрок поменял, лежат в `.pg/PlayerControls.json`. Удали файл — вернутся обычные.

## Все устройства (10.12)

«＋ Чем вызывать» → **«Любое устройство…»** → «Выбрать…»: дерево всех устройств с поиском и кнопка **«Слушать»** —
нажми клавишу, кнопку мыши, геймпада или джойстика, сдвинь стик, и он выберется сам (для действия-стика — сам стик,
для кнопки — кнопка).

| Устройство | Что есть |
|---|---|
| Клавиатура | все клавиши: буквы, цифры, знаки, F1–F24, цифровой блок (`Key/Numpad1`…), PrintScreen, Pause, Menu, Super |
| Мышь | кнопки, «Назад» и «Вперёд» (`Mouse/Back`, `Mouse/Forward`), движение, колесо, положение (`Mouse/Position`, −1…1) |
| Геймпад | всё обычное; задние кнопки (`Pad/LeftPaddle1` — L4 на Steam Deck, R4/L5/R5, P1–P4 на Elite); «Домой», «Поделиться»; оси стиков по отдельности (`Pad/LeftStickX`); тачпады (`Pad/Touchpad`, на Deck ещё `Pad/Touchpad2`) и их касания; гироскоп (`Pad/Gyro` — поворачивай геймпад, как мышь) и наклон (`Pad/Tilt`) |
| Джойстик, руль, педали | `Joy/Button1`…`32`, `Joy/Axis1`…`8`, крестовина `Joy/Hat` |
| Касания экрана | `Touch/Press`, `Touch/Position`, `Touch/Delta` (в собранной игре) |

Подпись на геймпаде Steam Deck — как у Xbox (A, B, X, Y). Проверено на **виртуальных** устройствах SDL (DeviceExtrasTests);
на настоящем Steam Deck, Elite и руле — не проверено.

## Осталось

Значки кнопок картинками (нужен интерфейс игры), касания, гироскоп, VR, несколько игроков за одним
компьютером, события-подписки, проверка на Steam Deck.


## Полёт пегаса (FlyController)

Компонент `FlyController` рядом с `ThirdPersonMovement` — перенесён из её World without Time. В воздухе держи **Glide**
(Space / Pad South) — парит; **FlyUp** (R / LB) — взлёт, чем дольше держишь, тем сильнее; **FlyDown** (C / LT) — пике,
скорость падения уходит вперёд. Отпустила парение — летит по инерции и падает. Нет действия `Glide` в проекте —
парит та же кнопка, что Jump. В коде игры: `IsGliding`, `IsFlyingUp`, `IsDiving`, `Tilt` (наклон в повороте для анимации).
Пока нет: стамины и зон, где летать нельзя. Код: `engine/src/PG.Game/Locomotion/FlyController.cs`.
