# Физика в коде

## Касания: методы внутри компонента

```csharp
public partial struct Coin : IComponent
{
    void OnTriggerEnter(Contact contact, ObjectLink self)
    {
        if (contact.Other.Name == "Pony") self.Destroy();
    }
}
```

| Метод | Когда |
|---|---|
| `OnTriggerEnter`, `OnTriggerStay`, `OnTriggerExit` | зона: у Collider включён `IsTrigger` |
| `OnCollisionEnter`, `OnCollisionStay`, `OnCollisionExit` | удар о твёрдое |

В скобках — что нужно: `Contact contact` (`contact.Other` — кто, `Point` — где, `Normal` — куда смотрит поверхность, `Speed` — как сильно), `ObjectLink self` (я сам), `ref Transform transform`, `in Time time`, `in GameInput input`.
Хотя бы у одного из двоих должен быть `RigidBody` или движение героя.

## Collider по форме модели

У Collider выбери `Shape` = `Mesh`. Больше ничего делать не надо, движок сам выберет вид:

- неподвижный объект — точная форма, треугольник к треугольнику: дом, скала, мост;
- с `RigidBody` или `IsTrigger` — несколько выпуклых частей в одном теле: быстро и не проваливается. Движок делит модель сам:
  сначала на отдельные детали (ножки и сиденье стула), потом вогнутую деталь пополам по длинной стороне, пока оболочка
  части не станет близка к ней самой. Поэтому в подвижную чашку можно уронить шарик. Частей не больше 24; самые мелкие
  впадины (уже 1/16 детали) закрываются. Объём частей делит массу тела.

В настройках модели (щелчок по файлу) можно выбрать `Collider` = `Mesh`: тогда он появится сам, когда модель ставят в сцену.

## Увидеть Collider

Выдели объект: зелёный контур — то, что на самом деле построила физика, он виден и сквозь предметы. Дети тоже показаны. Выключить: список «Гизмо» над сценой.

Если у Capsule высота не больше ширины, физика берёт коробку — контур это покажет.

## Лучи

```csharp
if (Physics.Raycast(transform.Position, transform.Forward, out var hit, 10, self))
    Console.WriteLine($"{hit.Object.Name}, {hit.Distance} м");
```

| Команда | Что делает |
|---|---|
| `Physics.Raycast` | луч. Последний параметр — кого не замечать |
| `Physics.SphereCast` | толстый луч |
| `Physics.OverlapSphere(place, 3)` | все внутри шара: взрыв |
| `Physics.CheckSphere(place, 1)` | есть ли там кто-нибудь |

Зоны лучи не замечают.

## Создавать и удалять объекты

```csharp
public partial struct Gun : IComponent
{
    public PrefabLink Bullet;       // сюда перетаскивают .pgprefab

    void Update(in Transform transform, in GameInput input)
    {
        if (input.Attack.Performed) Bullet.Instantiate(transform.Position, null, transform.Forward * 30);
    }
}
```

Копия появляется в конце кадра. Ссылкой, которую вернул `Instantiate`, можно пользоваться сразу: она оживёт вместе с копией.
`self.Destroy()` убирает объект вместе с детьми. Сцена в редакторе не меняется.

## Слои и теги

«Правка → Слои и теги…». Слой у объекта один, тегов сколько угодно; выбираются вверху «Свойств».

```csharp
if (Physics.Raycast(from, way, out var hit, 10, Layers.Enemy, Layers.Wall)) { }     // луч видит только эти слои
if (Physics.Raycast(from, way, out hit, 10, Layer.AllExcept(Layers.Player))) { }    // все, кроме
if (contact.Other.HasTag(Tags.Player)) { }
var hero = Tags.Player.Find();
```

Никаких битов, а опечатку в имени поймает компилятор. Там же таблица, кто с кем сталкивается.

## Двери и соединения

**Дверь:** «Создать → Мир → Дверь» или компонент `Door`. Петля сама встаёт на край, о раму и пол дверь не бьётся.

| Поле | Что делает |
|---|---|
| `Hinge` | с какой стороны петля |
| `OpenAngle`, `BothWays` | на сколько и в обе ли стороны открывается |
| `CloseForce` | доводчик; 0 — остаётся открытой |
| `Friction` | тугая ли |

**Joint:** нужен `RigidBody` на том же объекте. `Connected` пусто — крепится к миру.

| Kind | Что это |
|---|---|
| `Fixed` | склеить |
| `Hinge` | петля |
| `Slider` | ползёт по оси: лифт, ящик стола |
| `Spring` | пружина |
| `Rope` | верёвка: держит, но не толкает |

`BreakForce` — с какой силы рвётся; 0 — никогда. Объект с `RigidBody` внутри другого объекта теперь тоже двигает физика;
родитель при этом двигаться не должен.

## Машина: WheelCollider

Корпус машины — объект с `RigidBody` (масса около 1000) и `Collider`. Внутри него — пустые объекты там, где у колёс
оси, на каждом `WheelCollider`. Модель колеса положи внутрь объекта колеса: она сама крутится, поворачивает рулём и
ходит на пружине. Колесо — луч вниз с пружиной, своего тела у него нет: на кочках машина не прыгает от ударов колёс.

| Поле | Что делает |
|---|---|
| `Radius`, `Mass` | размер колеса; масса — как быстро оно раскручивается в воздухе |
| `SuspensionDistance`, `Spring`, `Damper` | ход пружины в метрах, её жёсткость (машине в тонну — около 35000 на колесо) и гашение качки |
| `ForwardFriction`, `SidewaysFriction` | сцепление вдоль и вбок: 1 — сухой асфальт, 0,3 — лёд; меньше вбок — заносит |
| `MotorTorque`, `BrakeTorque`, `SteerAngle` | мотор и тормоз в ньютон-метрах, руль в градусах (плюс — вправо) |

Из кода: `ref WheelCollider wheel`, затем `wheel.MotorTorque = 400; wheel.SteerAngle = 25;`. Что с колесом сейчас:
`IsGrounded`, `Rpm`, `Compression`, `HitPoint`, `HitNormal`, `ForwardSlip`, `SidewaysSlip`, `Center` и `Rotation` (где
середина колеса и как оно повёрнуто в мире). В «Сцене» колесо — зелёный круг на всю пружину вниз (галочка «Коллайдеры»).

Код: `PG.Game/Vehicles/WheelCollider.cs`, расчёт — `PG.Physics/Wheels.cs`, связь со сценой — `PG.EditorHost/Scene/SceneWheels.cs`.

## Чего нет

Тряпичной куклы.
