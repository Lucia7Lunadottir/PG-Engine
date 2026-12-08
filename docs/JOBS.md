# Несколько ядер

**Систему делит движок.** Обычную — от нескольких тысяч объектов: лёгкую работу раздавать дольше, чем сделать. Тяжёлую пометь `[Heavy]`, и хватит нескольких десятков:

```csharp
public partial struct Enemy : IComponent
{
    [Heavy]
    void Update(ref Transform transform, in Time time)
    {
        // ищу путь, смотрю лучами, выбираю цель
    }
}
```

**Свой цикл:**

```csharp
var distances = new float[enemies.Length];
Jobs.For(enemies.Length, i => distances[i] = Vector3.Distance(enemies[i], hero));
```

Правило одно: каждый объект меняет только себя, каждый номер пишет только в своё место. За этим никто не следит.

Аналога Burst нет: код ускоряет обычный компилятор .NET. `Vector3` и `Vector4` уже быстрые.
