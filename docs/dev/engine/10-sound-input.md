# 10. Звук и ввод

Звук и ввод устроены одинаково: каждый кадр C# считает **числа** (громкость в каждом ухе, сила нажатия), а тяжёлая работа
— в своём месте: звук — в потоке miniaudio на C, ввод — в SDL3. Ниже — формулы из кода.

# Звук

## 1. Слои

```
PG.Audio/Voice.cs, AudioPlayer.cs    C#: где источник и уши → громкость в каждом ухе, высота тона, глушение
        │  pg_voice_set (раз в кадр)
engine/native/pg_audio.c             C: miniaudio + наша обработка голоса; свой поток, 48 000 отсчётов в секунду
```

Кадр игры может длиться 100 мс, а звуковая карта просит порцию каждые ~10 мс: не успел — щелчок. Поэтому C# только
**сообщает числа**, а сам звук считает поток miniaudio, независимо от кадра.

## 2. Громкость: формулы

`PG.Audio/Voice.cs`, раз в кадр на каждый голос:

```csharp
public void Update(in Ears ears, float delta)
{
    ...плавное появление и затухание (Fade)...
    var way = Position - ears.Position;                                                      // (1)
    float distance = way.Length(),
          aside = Spatial ? Aside(distance, Near) : 0,                                       // (2)
          open = 1 - (1 - Open) * aside;                                                     // (3)
    Loudness = Volume * Fade * (Spatial ? Distance(distance, Near, Far, Rolloff) : 1)
             * (1 - WallLoss * (1 - open));                                                  // (4)
    float pan = distance > .01f ? Vector3.Dot(way / distance, ears.Right) * aside * Sides : 0;   // (5)
    var (right, left) = MathF.SinCos((pan + 1) * MathF.PI / 4);                              // (6)
    var d = new Native.VoiceDesc
    {
        Left = Loudness * left * MathF.Sqrt(2), Right = Loudness * right * MathF.Sqrt(2),
        Mono = aside, Pitch = Pitch * Shift(way, distance, ears), Open = open, Loop = Loop ? 1 : 0,
    };
    Native.pg_voice_set(number, &d);                                                         // (7)
}
```

1. От ушей к источнику. Уши — у **героя**, а не у камеры: иначе поворот камеры менял бы громкость.
2. «Насколько звук уже сбоку»: вплотную — вокруг нас (0), дальше `Near` — с одной стороны (1). Плавно:
   ```csharp
   float t = Math.Clamp(distance / Math.Max(1, near), 0, 1);
   return t * t * (3 - 2 * t);
   ```
3. `Open` — насколько не загорожен (5 лучей до источника, `AudioWalls.cs`). Вплотную стена не глушит.
4. **Громкость** = громкость × появление × затухание с расстоянием × потеря за стеной (до 35 %).
5. **Панорама**: `dot(направление на звук, право ушей)` — справа +1, слева −1; × `aside` (вплотную — посередине) ×
   `Sides` (0,75 — не до конца в одно ухо, звучит естественнее).
6. **Постоянная мощность**: `sin` и `cos` от угла 0…90°. `sin² + cos² = 1` — сумма мощности в двух ушах одна и та же,
   куда ни повернись. Простое «левое = 1 − правое» проваливает громкость посередине.
7. Числа — в C.

Затухание с расстоянием (`Voice.Distance`):

```csharp
if (distance <= near) return 1;
if (distance >= far) return 0;
float left = (far - distance) / (far - near);                              // доля пути от Far до Near
return rolloff switch
{
    AudioRolloff.Linear => left,
    AudioRolloff.Realistic => Math.Max(near, .1f) / distance * Math.Min(1, left * 4),   // вдвое дальше — вдвое тише; последняя четверть — в тишину
    _ => left * left,
};
```

Эффект Доплера (`Voice.Shift`):

```csharp
float closing = Vector3.Dot(ears.Velocity - Velocity, way / distance) * Doppler;     // с какой скоростью сближаемся
return Math.Clamp(SoundSpeed / Math.Max(50, SoundSpeed - closing), .5f, 2);         // 343 м/с — скорость звука
```

Летит к нам — тон выше, от нас — ниже. Пределы 0,5…2 — чтобы быстрый предмет не визжал.

## 3. Обработка в C: без щелчков

`engine/native/pg_audio.c` — узел обработки голоса в графе miniaudio, зовётся на каждую порцию отсчётов:

```c
static void tone_process(ma_node* self, const float** in, ma_uint32* in_frames, float** out, ma_uint32* out_frames)
{
    Tone* t = (Tone*)self;
    float open = get(&t->open), gain[2] = { get(&t->left), get(&t->right) }, mono = get(&t->mono);   // (1)
    ...
    for (ma_uint32 i = 0; i < *out_frames; i++)                                     // (2)
    {
        t->now += (open - t->now) * .0005f;                                         // (3)
        t->joined += (mono - t->joined) * .0007f;
        float k = t->now >= .999f ? 1 : .03f + .97f * t->now * t->now * t->now,     // (4)
              middle = (in[0][i * 2] + in[0][i * 2 + 1]) / 2;
        for (int c = 0; c < 2; c++)                                                 // левый, правый
        {
            t->gain[c] += (gain[c] - t->gain[c]) * .0007f;                          // (3)
            float x = in[0][i * 2 + c];
            x += (middle - x) * t->joined;                                          // (5)
            t->z[c] += (x - t->z[c]) * k;                                           // (4)
            out[0][i * 2 + c] = t->z[c] * t->gain[c];                               // (6)
        }
    }
}
```

1. Числа, которые прислал C# (`pg_voice_set`). `get` — атомарное чтение: C# пишет из своего потока.
2. Каждый отсчёт; два канала лежат подряд (`i * 2 + c`).
3. **Плавно к цели**: каждый отсчёт — на 0,05–0,07 % ближе к новому значению. C# шлёт числа раз в кадр (скачком), а
   скачок громкости — это щелчок. Так новое значение доходит за несколько тысяч отсчётов (десятки миллисекунд).
4. **Глушение за стеной** — фильтр нижних частот в одну строку: `z += (x − z) × k`. При `k = 1` звук как есть; при малом
   `k` выход едва догоняет вход — остаётся только глухой низ.
5. Вплотную — звук «вокруг»: каналы сводятся к середине (`mono`).
6. Громкость в ухе.

## 4. Голос: создание

```c
PG_API int pg_voice_add(const char* path, int bus, int stream)
{
    ...найти свободное место (MAX_VOICES)...
    ma_uint32 flags = (stream == 1 ? MA_SOUND_FLAG_STREAM : stream == 0 ? MA_SOUND_FLAG_DECODE : 0)   // (1)
                    | MA_SOUND_FLAG_NO_SPATIALIZATION;                                                 // (2)
    sound_from_file(path, flags, stream == 2, (ma_node*)&v->tone, &v->sound);
    ma_node_attach_output_bus(&v->tone.node, 0, buses[bus], 0);                                         // (3)
    ...
}
```

1. Короткий звук — распаковать в память целиком (`DECODE`); длинный (музыка) — читать с диска по ходу (`STREAM`).
2. 3D-звук miniaudio выключен: «стороны и дальность считаем сами: у miniaudio они слишком резкие» (раздел 2).
3. Голос → его группа микшера (`bus`): громкость и эффекты группы, группы складываются в общий выход.

Разовых звуков одновременно до 64 (`AudioPlayer.cs`): новому уступает самый тихий.

# Ввод

## 5. Действие из привязок

Код игры знает **действие** («Прыжок», «Ход»), а **привязки** говорят, чем его вызвать. `PG.Game/Inputs/InputAction.cs`,
каждый кадр:

```csharp
public void Update(InputSnapshot now, bool on, float delta)
{
    var full = Vector4.Zero;
    foreach (var binding in bindings)
    {
        var v = binding.Get(now);
        if (Strength(v) > Strength(full)) full = v;     // (1) сильнее всего нажатое устройство главнее
    }
    full = (processors ?? InputProcessors.None).Apply(full);              // (2) мёртвая зона, инверсия…
    var best = new Vector2(full.X, full.Y);
    float press = gesture.PressPoint ?? InputDefaults.Now.PressPoint;    // (3) 0,5 — «нажато»
    ...
    bool before = Button.Held,
         held = Value.Length() >= (before ? press * InputDefaults.Now.ReleaseThreshold : press);   // (4)
    var b = new ButtonControl { Held = held, Pressed = held && !before, Released = !held && before, ... };   // (5)
    gesture.Step(ref b, time, delta);                                    // (6) удержание, двойное нажатие
    Button = b;
}
```

1. «Ход» = WASD **и** левый стик: берётся то, что нажато сильнее.
2. Обработка значения — раздел 6.
3. Курок и стик — числа 0…1; «нажато» — от 0,5.
4. **Гистерезис**: нажато от 0,5, а отпущено только ниже 0,5 × 0,75. Без этого курок у порога дрожал бы «нажат — отпущен»
   каждый кадр.
5. `Pressed` — нажалось **в этом кадре**, `Released` — отпустилось в этом кадре, `Held` — держится.
6. Жесты: удержание, двойное нажатие.

## 6. Мёртвая зона стика

`PG.Game/Inputs/InputProcessors.cs`:

```csharp
internal static float Zone(float x, float min, float max)
{
    (min, max) = (min > 0 ? min : InputDefaults.Now.DeadzoneMin, max > 0 ? max : InputDefaults.Now.DeadzoneMax);   // 0,125 и 0,925
    float a = MathF.Abs(x);
    if (a < min) return 0;                                                     // (1)
    return MathF.Sign(x) * Math.Min(1, (a - min) / Math.Max(1e-4f, max - min));   // (2)
}

internal static Vector2 Stick(Vector2 v, float min, float max)
{
    float length = v.Length();
    return length < 1e-6f ? Vector2.Zero : v / length * Zone(length, min, max);   // (3)
}
```

1. Стик в покое не стоит ровно в нуле — меньше 0,125 считается нулём, иначе герой ползёт сам.
2. От `min` до `max` — растянуть на 0…1: сразу за мёртвой зоной — плавный старт, а не скачок на 0,125. Больше 0,925 —
   уже полный ход (старые стики не дотягивают до 1).
3. Для стика — по **длине** вектора, а не по осям отдельно: иначе по диагонали мёртвая зона была бы квадратной и
   движение «залипало» на осях.

Устройства (клавиатура, мышь, геймпады, джойстики, гироскоп) читает **SDL3** (`PG.Devices`). Клавиши узнаются **по месту**
(scancode), а не по букве: WASD на русской раскладке — те же клавиши.

## Как сделать своё

- **Свой эффект звука** — в `tone_process` или новый узел miniaudio в `pg_audio.c`; поле — в `VoiceDesc` в **обоих**
  местах (`pg_audio.c` и `PG.Audio/Native.cs`, порядок полей одинаковый); пересобрать натив.
- **Своя обработка ввода** (как мёртвая зона) — строка в словаре `InputProcessors` («AxisDeadzone» => …).
- **Своё устройство** — `PG.Devices` (SDL3 знает большинство), путь вида `Pad/…`.

## Проверить

- Звук без колонок: `PG_SILENT=1`, тесты `engine/tests/PG.Audio.Tests`; на слух — только с твоего «да».
- Ввод: виртуальные устройства SDL — `engine/tests/PG.Devices.Tests/DeviceExtrasTests.cs`.
