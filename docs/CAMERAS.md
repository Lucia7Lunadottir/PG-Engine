# Камеры, как Cinemachine

Названия и поведение — как в Cinemachine 3. Код свой: исходники Cinemachine разрешено использовать только внутри Unity.

**Создать → Камеры.** Перетащи героя в `Follow`; пустой `LookAt` значит «смотри на него же». Снимает та, у которой `Priority` больше.
Выдели камеру и открой «Игру»: увидишь, что видит именно она.

**Герой и камеры.** Виртуальная камера всегда важнее своей камеры героя, и герой идёт туда, куда смотрит она.
Отрицательный `Priority` усыпляет камеру: снимать снова будет камера героя.

## Position Control: где камера

| Режим | Что делает |
|---|---|
| `Follow` | едет за целью на расстоянии `Offset`. `Binding` — поворачиваться ли вместе с ней |
| `OrbitalFollow` | мышь крутит вокруг цели (FreeLook). `ThreeRing` — три кольца |
| `ThirdPersonFollow` | из-за плеча. `CameraSide`: 0 — левое, 1 — правое |
| `PositionComposer` | не крутится, а ездит так, чтобы цель была в кадре |
| `HardLock` | ровно в цели |
| `SplineDolly` | по рельсам: перетащи в `Spline` объект «Рельсы камеры» |

## Rotation Control: куда смотрит

| Режим | Что делает |
|---|---|
| `RotationComposer` | держит цель в точке экрана. Жёлтая рамка в «Игре» — мёртвая зона, синяя — мягкая |
| `HardLookAt` | всегда точно на цель |
| `PanTilt` | крутит мышь |
| `SameAsTarget` | туда же, куда цель |

## Управляющие: объект с `CameraManager`, камеры — его дети

| Режим | Кто снимает |
|---|---|
| `ClearShot` | первая по `Priority`, которой стена не загораживает цель |
| `StateDriven` | та, чьё **имя** совпадает с состоянием аниматора: камера «Run» — когда бежит |
| `Sequencer` | по очереди, каждая `HoldTime` секунд |
| `Mixing` | все сразу: кадр — смесь их кадров, доля каждой — её `MixWeight`. Меняй `MixWeight` анимацией или Timeline — камера плавно перетекает. Переход на смесь с другой камеры — `BlendStyle`/`BlendTime` управляющего |

## Ещё

| Что | Как |
|---|---|
| дрожание | `Noise` |
| не заходить за стены | `AvoidObstacles` |
| не выходить из коробки объекта | `ConfineTo` |
| весь кадр внутри коробки (края уровня в 2D) | `ConfineTo` + `ConfineScreen`: край экрана на глубине цели не выходит за стенки |
| наверху и внизу орбиты свой угол обзора и дрожание | компонент `OrbitModifier` рядом с `VirtualCamera` (`OrbitalFollow`) |
| камера в Timeline | дорожка «Камера» на объекте камеры: пока идёт клип, снимает она, какая бы ни была `Priority`; переход — её `BlendStyle` |
| группа целей | «Группа целей камеры»: участники — её дети; `GroupFraming` вмещает всех в кадр |
| взрыв, удар | компонент `ImpulseSource` или `CameraImpulse.At(place, 1f)` из кода |
| свой переход от одной камеры | `BlendFrom` |

## Из кода

```csharp
public partial struct BossCamera : IComponent
{
    public ObjectLink Boss;

    void Update(ref CameraControl camera, in Transform transform)
    {
        // босс рядом — эта камера главная
        camera.Priority = Vector3.Distance(Boss.Position, transform.Position) < 15 ? 50 : -1;
    }
}
```

`camera.IsLive` — снимает сейчас, `camera.JustStarted` — начала в этом кадре.

## Точка мира на экране и обратно: MainCamera

```csharp
var head = MainCamera.WorldToScreenPoint(transform.Position + Vector3.UnitY * 2);   // пиксели от левого нижнего угла
if (head.Z > 0) { … }                                   // Z — метров до точки; ≤ 0 — она за спиной камеры
var part = MainCamera.WorldToViewportPoint(target);     // то же в долях экрана, 0…1 — удобно для интерфейса (left: 40%)
var spot = MainCamera.ScreenToWorldPoint(new Vector3(x, y, 10));   // точка в 10 м за этим местом экрана
var (from, way) = MainCamera.ScreenPointToRay(new Vector2(x, y));
bool seen = MainCamera.Sees(enemy);                     // перед камерой и в кадре
```

Ещё `MainCamera.Position`, `Rotation`, `FieldOfView`, `PixelSize`. Это камера, из которой сейчас смотрит игрок
(живая виртуальная или камера сцены). Курсор в мире — `Pointer` (`TURNS.md`).

## Раскадровка: Storyboard

Компонент на виртуальной камере: картинка поверх её кадра, пока камера живая. Ролик собирают из рисунков раньше, чем
готова сцена, а потом сверяют кадр с рисунком. При переходе между камерами картинка тает вместе со своей камерой.
Рисуется под интерфейсом игры.

| Поле | Что делает |
|---|---|
| `ShowImage`, `Image` | показывать ли картинку и какую |
| `Aspect` | `Fit` — целиком, `Fill` — на весь экран с обрезкой, `Stretch` — растянуть по экрану |
| `Alpha`, `Scale`, `Center`, `Rotation` | прозрачность, размер, сдвиг середины (доли полуэкрана) и поворот по часовой |
| `MuteCamera` | чёрный экран вместо кадра: видно только картинку |
| `SplitView` | шторка: картинка только левее линии; 0 — левая половина, 1 — весь экран, −1 — нигде |

Код: `PG.Game/Components/Storyboard.cs`, показ — `PG.EditorHost/Play/PlayStoryboard.cs`.
