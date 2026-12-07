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

В скобках — что нужно: `Contact contact`, `ObjectLink self` (я сам), `ref Transform transform`, `in Time time`, `in GameInput input`.
Хотя бы у одного из двоих должен быть `RigidBody` или движение героя.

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

## Чего нет

Слоёв физики (LayerMask), точки удара в `Contact`, соединений (Joint), формы по сетке модели. Герой скользит вдоль стен
без `OnCollisionEnter`: твёрдая стена его не «ударяет». Создавать объекты из кода (Instantiate) пока нельзя.
