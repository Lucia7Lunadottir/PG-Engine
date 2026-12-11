# Пошаговая игра

Ходы по очереди, поле из клеток, «куда можно дойти», путь в обход препятствий, выбор клетки мышью. Подходит для
тактики (как XCOM, Fire Emblem, Heroes), настольных игр и шахматоподобного. Всё — компоненты и узлы «Логики»,
код не обязателен.

## Из чего состоит

| Компонент | На чём | Что делает |
|---|---|---|
| **TurnManager** | один объект на сцену (например, «Доска») | чей ход, раунды. `Teams` — команды по порядку, `Order` — как ходят, `AutoEnd` — ход сам кончается, когда действий не осталось |
| **TurnUnit** | каждый участник | `Team` — его команда, `Initiative` — кто раньше (при `Order = Initiative`), `Actions` и `Moves` — сколько действий и шагов за ход |
| **GridMap** | объект поля | клетки: `CellSize`, `Width`, `Height`, `Shape` (квадраты или шестиугольники), `Diagonal`; `Marker` — чем подсвечивать клетки |
| **GridBlocker** | камни, стены, деревья | клетку не пройти |

Все четыре — в **Добавить компонент → Пошаговая игра**. Клетка (0, 0) — там, где стоит объект с `GridMap`; клетки
идут вдоль X и Z. Клетку занимает и каждый TurnUnit: через своих и чужих не пройти.

## Как ходит

| `Order` | Как | Похоже на |
|---|---|---|
| `Teams` | вся команда, потом следующая | Advance Wars, шахматы |
| `Initiative` | по одному, у кого `Initiative` больше — раньше | Heroes, Divinity |

В начале хода у ходящих очки (`Actions`, `Moves`) возвращаются, и у их логики срабатывает событие **OnTurnStart**,
в конце — **OnTurnEnd**. Ход заканчивает узел **EndTurn** (или сам, с `AutoEnd`). После последней команды —
следующий раунд. Команда без участников пропускается.

## Первый ход за 10 минут

1. **Поле.** Создай объект «Доска»: компоненты `GridMap` (Width 8, Height 8) и `TurnManager` (Teams: `Ponies`, `Wolves`).
   Подсветка клеток работает сразу — встроенным квадратом чуть меньше клетки; цвет — материал в `GridMap` →
   `MarkerMaterial` (например, красный со свечением). Своя форма — `Marker`: плоская модель .glb размером в клетку.
2. **Участники.** Пони: `TurnUnit` (Team `Ponies`, Moves 4). Волк: `TurnUnit` (Team `Wolves`). Камень: `GridBlocker`.
3. **Логика пони** — показать, куда можно, и идти туда, куда щёлкнули:

```text
OnTurnStart → ShowCells( ReachableCells(From: Self, Steps: MovesLeft(Self), Who: Self) )

OnButton(Click) → Branch( IsMyTurn(Self) )
    True → SpendMoves(Target: Self, Count: GridSteps(Self, PointerCell))
        True  → HideCells → Walk(Path: GridPath(Self, PointerCell, Self)) → Completed → EndTurn
        False → Log("Так далеко не дойти")
```

   `Click` — своё действие: в «Управлении» добавь действие `Click` и привяжи к левой кнопке мыши (и к нижней кнопке
   геймпада). Готового такого действия в новом проекте нет.
4. **Логика волка** — пока просто: `OnTurnStart → Delay(1) → EndTurn`. Потом — подойти к ближайшему пони: `ObjectsWithTag`
   + свой метод «ближайший» (метод может вернуть объект) + `GridPath`.

## Бой целиком на «Логике» (проверено 11.12)

Один граф `Fighter` на всех — пони и волков; кто враг, задаёт переменная `Foes` (метка врагов) в «Свойствах»
объекта. Ход — по инициативе (`TurnManager` → `Order: Initiative`), чтобы каждый ходил сам по себе.

```text
Method Nearest → Object:   BestSteps = 1000 → ForEach( ObjectsWithTag(Foes) )
                               Body: GridSteps(Self, Item) < BestSteps → BestSteps = …, Best = Item
                               Completed → Return(Best)
Method Approach(Who):      то же по ReachableCells(Self, MovesLeft(Self), Self): клетка ближе всех к Who → Spot
Method Hit(Amount) → float: HP = HP − Amount → HP ≤ 0 → Log(«… пала») → Destroy(Self) → Return(HP)

OnTurnStart → Call Nearest → Target = Result → Exists(Target)?
    нет → Log(ПОБЕДА)
    да  → GridSteps(Self, Target) ≤ 1 ?
          да  → SpendAction → CallOn(Target, Fighter.Hit, Amount: Power) → Log(«осталось » + Result) → EndTurn
          нет → Call Approach(Target) → SpendMoves(Length(GridPath(Self, Spot, Self)))
                → Walk(путь) → Completed → рядом? → удар, как выше : EndTurn
```

Целиком, узел за узлом, — `editor/tests/test_logic_battle.py`: тест собирает такой уровень (доска, камень, две пони,
волк) и смотрит бой до победы. Пони игрока вместо `OnTurnStart` ходит по щелчку — как в «Первом ходе» выше.

## Узлы

| Группа | Узлы |
|---|---|
| Ходы | `OnTurnStart`, `OnTurnEnd` (события), `EndTurn`, `IsMyTurn`, `CurrentTeam`, `Round`, `ActionsLeft`, `MovesLeft` |
| Потратить | `SpendAction`, `SpendMoves` — ветвятся: **True** — потрачено, можно действовать; **False** — не хватает или не твой ход |
| Сетка | `GridPath` (точки пути), `GridSteps`, `ReachableCells`, `SnapToCell`, `ShowCells`, `HideCells`, `Walk` (идти по пути, потом `Completed`) |
| Цена и видимость | `PathCost` (сколько стоит путь — столько и тратить `SpendMoves`), `CanSee` (стены закрывают), `InRange` (не дальше `Range` клеток и видно — атака лучника), `VisibleCells` (что видно — туман войны) |
| Мышь | `PointerCell` (середина клетки под курсором), `PointerObject` (объект под курсором — у него должен быть Collider) |

## Из C#

```csharp
public partial struct Knight : IComponent
{
    public void OnTurnStart(ObjectLink self)                      // зовётся в начале хода его команды
    {
        Grid.Show(Grid.ReachablePlaces(self.Position, Turns.MovesLeft(self), self));
    }

    void Update(ObjectLink self, in GameInput input)
    {
        if (!Turns.IsTurnOf(self) || !input.Click.Pressed || !Pointer.Ground(out var place)) return;
        var path = Grid.PathTo(self.Position, place, self);
        if (path.Length > 0 && Turns.SpendMoves(self, path.Length))
            Grid.Walk(self, path, speed: 4, then: "Knight.Arrived");
    }

    public void Arrived(ObjectLink self)
    {
        Grid.Hide();
        Turns.End();
    }
}
```

| Класс | Главное |
|---|---|
| `Turns` | `Team`, `Round`, `Active`, `IsTurnOf`, `End`, `Spend`, `SpendMoves`, `ActionsLeft`, `MovesLeft` |
| `Grid` | `CellOf`, `Center`, `Snap`, `Neighbors`, `Distance`, `Path`, `PathTo`, `Reachable`, `ReachablePlaces`, `Taken`, `Show`, `Hide`, `Walk` |
| `Pointer` | `Screen`, `Ray`, `Hit`, `Object`, `Ground`, `Cell` — как `Camera.ScreenPointToRay` |

Подробно каждый — на сайте, **Scripting API**.

## Цена клеток, видимость, дальность

- **GridCost** на клетке (болото, снег): войти стоит `Cost` шагов. Путь (`GridPath`) обходит её, если в обход дешевле;
  `ReachableCells` считает с ценой; тратить — `SpendMoves(PathCost(...))`, а не длину пути.
- **GridBlocker** закрывает линию видимости; с галочкой `SeeThrough` (низкий забор, вода) — сквозь него видно.
- `CanSee`, `InRange` (лучник: `InRange(Self, Target, Range 4)` → `SpendAction` → удар), `VisibleCells` — клетки,
  которые видно. **Туман войны**: `ShowFog(Visible: VisibleCells(Self, 4))` — всё поле, кроме видимого, накрыто
  материалом `GridMap` → `FogMaterial` (тёмный полупрозрачный); `HideFog` — убрать. Видят несколько своих — сложи их
  `VisibleCells` в один массив (`ArrayAdd` в цикле). Врагов вне видимого спрячь `SetActive(false)`.
- В C#: `Grid.Costs()`, `Grid.Line(a, b)`, `Grid.CanSee`, `Grid.InRange`, `Grid.Visible`, `Grid.PathCost`.

## Сохранить партию

Узлы **SaveGame**, **LoadGame**, **HasSave** (поле `Slot` — имя сохранения; несколько слотов — разные имена), в C# —
`SaveGame.Save("slot1")`, `SaveGame.Load("slot1")`, `SaveGame.Has("slot1")`. Сохраняется у каждого объекта сцены
место, поворот, размер, включён ли он, и поля компонентов из кода и «Логики» (здоровье, счёт, ссылки на объекты, свои
перечисления) — и чей ход, раунд, оставшиеся очки. Павшие при загрузке исчезают. Копии префабов, созданные игрой
(`Spawn`), не возвращаются — их создаёт заново сама игра. Массивы и словари сохраняются.
Файл — `Saves/слот.json`: в редакторе — в `Library` проекта, в собранной игре — в папке игрока.

## Пока нет

Готовой затемнённой подсветки тумана нет — `ShowCells` одной моделью.
