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

## Ещё

| Что | Как |
|---|---|
| дрожание | `Noise` |
| не заходить за стены | `AvoidObstacles` |
| не выходить из коробки объекта | `ConfineTo` |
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

## Чего нет

Mixing Camera, Storyboard, 2D-ограничитель, модификаторы FreeLook, Timeline.
