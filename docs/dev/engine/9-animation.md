# 9. Анимация

Персонаж — сетка и **скелет** (дерево костей). Каждая вершина привязана к 1–4 костям с **весами**: вершина плеча на 70 %
следует за плечом, на 30 % — за грудью. **Клип** — как каждая кость поворачивается во времени.

У нас главная идея: **все кадры всех клипов считаются один раз** при загрузке и лежат в памяти видеокарты. Каждый кадр
процессор говорит копии только «какие кадры смешать и с какими весами» — остальное делает шейдер вершин. Поэтому толпа в
5 000 персонажей почти бесплатна. Ниже — по коду.

## 1. Где лежат позы

`PG.Rendering/Animation/PoseBank.cs`: «все позы одной модели в памяти видеокарты; кадр 0 — исходная поза; общие для всех
копий модели». Устройство буфера `PgPoses`:

```
кадр 0:  кость 0 (3 строки матрицы), кость 1 (3 строки), …, кость N
кадр 1:  кость 0, кость 1, …
…
```

Номер строки = `(кадр × число_костей + кость) × 3 + строка`. 73 кости и 10 с анимаций — около 1 МБ на модель, сколько бы
копий ни стояло.

Клип в этом буфере — отрезок кадров (`PG.Core/Animation/ClipPlayer.cs`):

```csharp
public readonly record struct ClipRange(int First, int Frames, float Length, bool Loop);
//                                       с какого кадра, сколько, секунд, по кругу ли
```

## 2. Проигрыватель: время → номер кадра, переход

`PG.Core/Animation/ClipPlayer.cs`:

```csharp
public bool Play(ClipRange clip, float blendTime, bool restart = false)
{
    if (clip == now && !restart) return true;                       // (1)
    if (left > 0 && !restart) return false;                         // (2)
    (before, beforeTime, beforeRate) = (now, nowTime, nowRate);     // (3)
    float part = clip.Loop && now.Loop && now.Length > 0 ? nowTime / now.Length : 0;
    (now, nowTime, blend, left) = (clip, part * clip.Length, blendTime, blendTime);   // (4)
    return true;
}

public void Step(float delta, float rate)
{
    nowRate = rate;
    ...
    nowTime = Move(now, nowTime, delta * rate);                     // (5)
    beforeTime = Move(before, beforeTime, delta * beforeRate);      //     прежний тоже идёт, пока гаснет
    left = Math.Max(0, left - delta);
}

private static float Move(ClipRange clip, float time, float step)
{
    if (clip.Length <= 0) return 0;
    time += step;
    return clip.Loop ? time - MathF.Floor(time / clip.Length) * clip.Length     // (6)
                     : Math.Clamp(time, 0, clip.Length);
}

private static float FrameOf(ClipRange clip, float time) =>
    clip.Length <= 0 ? clip.First : clip.First + Math.Clamp(time / clip.Length, 0, 1) * (clip.Frames - 1);   // (7)

public float Fade => left <= 0 || blend <= 0 ? 0 : Smooth(left / blend);         // (8)
private static float Smooth(float t) => t * t * (3 - 2 * t);
```

1. Тот же клип уже идёт — ничего не делать (код игры зовёт `Play` каждый кадр).
2. Идёт переход — новый ждёт, иначе поза дёрнется.
3. Текущий становится «прежним».
4. **Из ходьбы в бег — с той же ноги**: новый клип начинается с той же доли цикла, что прежний.
5. Время клипа идёт с его скоростью (`rate`).
6. Петля: остаток от деления на длину (`time mod Length`).
7. Время → **дробный** номер кадра в буфере: 12,4 — между кадрами 12 и 13.
8. Вес прежнего клипа: 1 в начале перехода, 0 в конце. `t²(3 − 2t)` (smoothstep) — переход плавно начинается и плавно
   кончается, без рывка.

## 3. Четыре числа на копию

Что смешать — `PG.Rendering/Animation/PoseBank.cs`, `SkinPose`:

```csharp
public Vector4 Frames, FrameWeights = Vector4.UnitX;      // до четырёх кадров (с долями) и их веса

public void Show(float frame) => (Frames, FrameWeights) = (new(frame, 0, 0, 0), Vector4.UnitX);   // (1)

public void Show(float now, float before, float fade) =>                                         // (2)
    (Frames, FrameWeights) = fade > .5f
        ? (new(before, now, 0, 0), new(fade, 1 - fade, 0, 0))
        : (new Vector4(now, before, 0, 0), new Vector4(1 - fade, fade, 0, 0));

public void ShowMixed(ReadOnlySpan<Matrix4x4> bones)                                             // (3)
{
    if (slot < 0) slot = bank.Rent();
    bank.Write(slot, bones);
    (Frames, FrameWeights) = (new(-slot - 1, 0, 0, 0), Vector4.UnitX);
}
```

1. Один клип: один кадр, вес 1.
2. Переход: два кадра — нынешнего и прежнего клипа. **Самый тяжёлый — первым**: вдали шейдер берёт только первый.
3. Сложная поза (слои, маски, IK) — её считает процессор и пишет в отдельный буфер; номер кадра **отрицательный** — знак
   шейдеру «бери из посчитанных».

Эти `Frames` и `FrameWeights` — поля `InstanceData` копии (глава 3, раздел 2).

## 4. Шейдер: кости и вершины

`PG.Rendering/Shaders/TransformationSkinning.sdsl.txt`:

```hlsl
float4 Pose(float frame, uint bone, uint row)                       // (1)
{
    if (frame < 0)
        return PgMixed[((uint)((-frame - 1) * PgMesh.x + 0.5f) + bone) * 3 + row].V;
    return PgPoses[((uint)(frame * PgMesh.x + 0.5f) + bone) * 3 + row].V;
}

float4 Between(float frame, uint bone, uint row)                    // (2)
{
    float low = floor(frame);
    return lerp(Pose(low, bone, row), Pose(ceil(frame), bone, row), frame - low);
}

float4 Bone(uint bone, uint row, float4 frames, float4 weights)     // (3)
{
    float4 result = Between(frames.x, bone, row) * weights.x;
    if (weights.y > 0)
        result += Between(frames.y, bone, row) * weights.y;
    if (weights.z > 0)
        result += Between(frames.z, bone, row) * weights.z + Between(frames.w, bone, row) * weights.w;
    return result;
}

float4 Skin(uint row, float4 frames, float4 weights)                 // (4)
{
    if (PgMesh.w < 0.5f)        // далеко: хватит одной кости и ближайшего кадра
        return Pose(floor(frames.x + 0.001f), streams.BlendIndices[0], row);
    return Bone(streams.BlendIndices[0], row, frames, weights) * streams.BlendWeights[0]
         + Bone(streams.BlendIndices[1], row, frames, weights) * streams.BlendWeights[1]
         + Bone(streams.BlendIndices[2], row, frames, weights) * streams.BlendWeights[2]
         + Bone(streams.BlendIndices[3], row, frames, weights) * streams.BlendWeights[3];
}
```

1. Строка матрицы кости `bone` в кадре `frame` — по формуле номера из раздела 1. `PgMesh.x` — число костей.
2. Между кадрами: дробный кадр 12,4 → 60 % кадра 12 + 40 % кадра 13 (`lerp`). Поэтому запечённые кадры не дёргаются.
3. Смесь до четырёх кадров с весами — переход, Blend Tree.
4. **Скин**: вершина привязана к 4 костям (`BlendIndices`) с весами (`BlendWeights`) — сумма их матриц с весами. Вдали
   (`PgMesh.w`) — одна кость, один кадр: одно чтение строки вместо до 32 (4 кости × 4 кадра × 2 соседних кадра).

```hlsl
void Skinned()
{
    float4 frames = Own(3);                         // (1) Frames копии
    float4 mixing = Own(4);                         //     FrameWeights копии
    ...мимика...
    float4 a = Skin(0, frames, mixing);             // (2) три строки матрицы кости
    float4 b = Skin(1, frames, mixing);
    float4 c = Skin(2, frames, mixing);
    float4 x = Own(0);                              // (3) место копии в мире
    float4 y = Own(1);
    float4 z = Own(2);
    float4 d = float4(0, 0, 0, 1);
    float4x4 world = float4x4(a * x.x + b * x.y + c * x.z + d * x.w,       // (4)
                              a * y.x + b * y.y + c * y.z + d * y.w,
                              a * z.x + b * z.y + c * z.z + d * z.w, d);
    streams.meshNormal /= max(world[0].xyz * world[0].xyz + world[1].xyz * world[1].xyz + world[2].xyz * world[2].xyz, 1e-8f);   // (5)
    streams.skinningBlendMatrix = transpose(world);
    streams.PositionWS = mul(float4(streams.Position.xyz, 1.0f), streams.skinningBlendMatrix);   // (6)
}
```

1. Строки 3 и 4 `InstanceData` этой копии — какие кадры и веса.
2. Матрица скина вершины — три строки (четвёртая всегда `0 0 0 1`).
3. Место копии в мире.
4. Мир × скин: одна матрица «из позы модели — в мир».
5. Вытянутая модель: нормаль тянется **наоборот** (делится на квадрат масштаба) — иначе свет на растянутой модели
   неправильный.
6. Вершина в мире.

## 5. Контроллер и слои

Что играть — решает контроллер (`PG.Core/Animation/Controller.cs`, `ControllerPlayer.cs`): состояния, переходы с
условиями по параметрам, Blend Tree (`BlendTree.cs`: 1D, 2D, по направлению). Его итог — список кусочков позы:

```csharp
public readonly record struct MotionSample(string Clip, float Part, float Weight);    // клип, где он (0–1), сколько весит
```

До четырёх кусочков без масок — прямо в `Frames`/`FrameWeights` (`PG.EditorHost/Scene/ControllerActor.cs`: недостающий
вес достаётся исходной позе), шейдер смешает сам. Слои с масками, IK (`FootIK`,
`LookAt`, `Reach`), пружины (`SpringBone`) — поза считается процессором (`RigMixer.cs`) и уходит через `ShowMixed`.
Поэтому они дороже: для героя и важных врагов, не для толпы.

## Как сделать своё

- **Новая смесь** (например, третий клип в переходе): заполнить `Frames.z/.w` и `FrameWeights.z/.w` в `SkinPose` —
  шейдер уже смешивает четыре.
- **Своя поза из кода** (как IK): посчитать матрицы костей на процессоре → `ShowMixed`.
- **Перенос анимации со скелета на скелет** — `RigMap.cs` (цепочки), `Retarget.cs`; как пользоваться — `docs/ANIMATION.md`.

## Проверить

- Тот же персонаж и клип, снимки по кадрам до и после.
- «Профайлер»: «Анимации» (процессор: контроллеры, IK) и «Видеокарта: непрозрачное ▸» по моделям.
- Тесты: `engine/tests/PG.Core.Tests`.
